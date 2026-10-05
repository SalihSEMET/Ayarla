using System.Net;
using System.Text;
using System.Text.Json;
using Ayarla.Application.Exceptions;
using Ayarla.Infrastructure.Services;
using Ayarla.Application.Models.BusinessLocation;
using Microsoft.Extensions.Caching.Memory;

namespace Ayarla.Infrastructure.Tests.Marketplace;

public sealed class BusinessAddressProviderTests
{
    private static long _providerUtcTicks = DateTimeOffset.UtcNow.AddYears(1).Ticks;
    [Fact]
    public async Task Catalog_resolves_only_valid_province_district_neighborhood_hierarchy()
    {
        var handler = new RoutingHttpMessageHandler(request =>
        {
            var path = request.RequestUri?.PathAndQuery ?? string.Empty;
            if (path.StartsWith("/v2/provinces?", StringComparison.Ordinal))
            {
                return Json("""
                    {"data":[{"id":34,"name":"İstanbul"}]}
                    """);
            }
            if (path.StartsWith("/v2/districts?", StringComparison.Ordinal))
            {
                return Json("""
                    {"data":[{"id":1103,"name":"Adalar","provinceId":34}]}
                    """);
            }
            if (path.StartsWith("/v2/neighborhoods?", StringComparison.Ordinal))
            {
                return Json("""
                    {"data":[{"id":40139,"name":"Burgazada","provinceId":34,"districtId":1103}]}
                    """);
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var client = new TurkiyeAddressCatalogClient(
            new HttpClient(handler) { BaseAddress = new Uri("https://catalog.test/") },
            cache);

        var address = await client.ResolveAsync(34, 1103, 40139);
        var cachedAddress = await client.ResolveAsync(34, 1103, 40139);

        Assert.Equal("İstanbul", address.ProvinceName);
        Assert.Equal("Adalar", address.DistrictName);
        Assert.Equal("Burgazada", address.NeighborhoodName);
        Assert.Equal(address, cachedAddress);
        Assert.Equal(3, handler.RequestCount);
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            client.ResolveAsync(34, 9999, 40139));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            client.GetDistrictsAsync(0));
    }

    [Fact]
    public async Task Geocoder_caches_successful_Turkey_results()
    {
        var handler = new RoutingHttpMessageHandler(_ => Json("""
            [{
              "lat":"40.879",
              "lon":"29.07",
              "display_name":"Burgazada, Adalar, İstanbul, Türkiye",
              "address":{"country_code":"tr","province":"İstanbul","county":"Adalar",
                "suburb":"Burgazada","road":"Kalpazankaya Sokak"}
            }]
            """));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var geocoder = new NominatimAddressGeocoder(
            new HttpClient(handler) { BaseAddress = new Uri("https://geocoder.test/") },
            cache,
            new SteppingTimeProvider());
        var address = new Ayarla.Application.Models.BusinessLocation.CanonicalBusinessAddress(
            34,
            "İstanbul",
            1103,
            "Adalar",
            40139,
            "Burgazada");

        var first = await geocoder.GeocodeAsync(address, "Kalpazankaya Sokak", "No 1");
        var second = await geocoder.GeocodeAsync(address, "Kalpazankaya Sokak", "No 1");

        Assert.Equal(40.879, first.Latitude);
        Assert.Equal(29.07, first.Longitude);
        Assert.Equal(first, second);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task Geocoder_reports_no_match_as_request_validation()
    {
        var handler = new RoutingHttpMessageHandler(_ => Json("[]"));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var geocoder = new NominatimAddressGeocoder(
            new HttpClient(handler) { BaseAddress = new Uri("https://geocoder.test/") },
            cache,
            new SteppingTimeProvider());
        var address = new Ayarla.Application.Models.BusinessLocation.CanonicalBusinessAddress(
            34,
            "İstanbul",
            1103,
            "Adalar",
            40139,
            "Burgazada");

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            geocoder.GeocodeAsync(address, "Bilinmeyen Sokak", "Geçersiz adres"));

        Assert.Equal(3, handler.RequestCount);
        Assert.Contains("yanlış olduğunu göstermez", exception.Message);
    }

    [Theory]
    [InlineData("237nolu sok.")]
    [InlineData("237 nolu sokak")]
    [InlineData("237. Sokak")]
    public async Task Geocoder_normalizes_numbered_streets_without_disclosing_address_details(string street)
    {
        var queries = new List<string>();
        var handler = new RoutingHttpMessageHandler(request =>
        {
            queries.Add(Query(request));
            return GeocodedJson("237. Sokak", "Örnek", "İstanbul", "Merkez");
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var geocoder = CreateGeocoder(handler, cache);
        var address = new CanonicalBusinessAddress(34, "İstanbul", 1, "Merkez", 2, "Örnek Mahallesi");

        await geocoder.GeocodeAsync(address, street, "Apartman No:12 Kat:5 Daire:9");

        Assert.Single(queries);
        Assert.Equal("237. Sokak, Örnek, İstanbul, Türkiye", queries[0]);
        Assert.DoesNotContain("Apartman", queries[0]);
        Assert.DoesNotContain("Daire", queries[0]);
        Assert.DoesNotContain("Merkez", queries[0]);
    }

    [Theory]
    [InlineData("Örnek Mahallesi")]
    [InlineData("Örnek Mah.")]
    [InlineData("Örnek Mh.")]
    [InlineData("Örnek Mahallesi Mahallesi")]
    [InlineData("Örnek MAHALLESİ")]
    public async Task Geocoder_preserves_named_streets_and_noncentral_districts(string neighborhood)
    {
        string? query = null;
        var handler = new RoutingHttpMessageHandler(request =>
        {
            query = Query(request);
            return GeocodedJson("19 Mayıs Sokak", "Örnek", "İstanbul", "Adalar");
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var address = new CanonicalBusinessAddress(34, "İstanbul", 1, "Adalar", 2, neighborhood);

        await CreateGeocoder(handler, cache).GeocodeAsync(address, "19 Mayıs Sokak", "Private details");

        Assert.Equal("19 Mayıs Sokak, Örnek, Adalar, İstanbul, Türkiye", query);
    }

    [Fact]
    public async Task Geocoder_tries_raw_street_then_explicit_neighborhood_fallback_with_three_request_cap()
    {
        var queries = new List<string>();
        var handler = new RoutingHttpMessageHandler(request =>
        {
            queries.Add(Query(request));
            return queries.Count == 3 ? GeocodedJson(null) : Json("[]");
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());

        var point = await CreateGeocoder(handler, cache)
            .GeocodeAsync(TestAddress(), "237nolu sok.", "Floor 2 Flat 10");

        Assert.Equal(3, queries.Count);
        Assert.StartsWith("237. Sokak, Burgazada", queries[0]);
        Assert.StartsWith("237nolu sok., Burgazada", queries[1]);
        Assert.Equal("Burgazada, Adalar, İstanbul, Türkiye", queries[2]);
        Assert.Equal(40.879, point.Latitude);
        Assert.All(queries, query => Assert.DoesNotContain("Floor", query));
        Assert.Equal(3, queries.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task Geocoder_accepts_matching_second_result_in_small_result_set()
    {
        var handler = new RoutingHttpMessageHandler(request =>
        {
            Assert.Contains("limit=3", request.RequestUri!.Query);
            return Json("""
                [{"lat":"40.879","lon":"29.07","display_name":"Wrong neighborhood",
                  "address":{"country_code":"tr","province":"İstanbul","county":"Adalar",
                    "suburb":"Başka","road":"Test Sokak"}},
                 {"lat":"40.879","lon":"29.07","display_name":"Matching address",
                  "address":{"country_code":"tr","province":"İstanbul","county":"Adalar",
                    "suburb":"Burgazada","road":"Test Sokak"}}]
                """);
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());

        var point = await CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), "Test Sokak", "Private");

        Assert.Equal("Matching address", point.DisplayName);
        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData("province", "Ankara")]
    [InlineData("county", "Başka İlçe")]
    [InlineData("suburb", "Başka Mahalle")]
    [InlineData("country_code", "de")]
    [InlineData("ISO3166-2-lvl4", "TR-06")]
    public async Task Geocoder_rejects_conflicting_address_hierarchy(string field, string value)
    {
        var handler = new RoutingHttpMessageHandler(_ =>
            GeocodedJson("Test Sokak", overrideField: field, overrideValue: value));
        using var cache = new MemoryCache(new MemoryCacheOptions());

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), "Test Sokak", "Private"));

        Assert.Equal(3, handler.RequestCount);
    }

    [Theory]
    [InlineData("NaN", "29.07")]
    [InlineData("Infinity", "29.07")]
    [InlineData("91", "29.07")]
    [InlineData("40.879", "181")]
    public async Task Geocoder_does_not_return_nonfinite_or_out_of_range_coordinates_as_cached_success(string latitude, string longitude)
    {
        var handler = new RoutingHttpMessageHandler(_ =>
            GeocodedJson("Test Sokak", latitude: latitude, longitude: longitude));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var geocoder = CreateGeocoder(handler, cache);

        await Assert.ThrowsAsync<RequestValidationException>(() => geocoder.GeocodeAsync(TestAddress(), "Test Sokak", "First"));
        await Assert.ThrowsAsync<RequestValidationException>(() => geocoder.GeocodeAsync(TestAddress(), "Test Sokak", "Second"));

        Assert.Equal(3, handler.RequestCount);
    }

    [Fact]
    public async Task Geocoder_caches_no_match_queries_without_disclosing_changed_details()
    {
        var handler = new RoutingHttpMessageHandler(_ => Json("[]"));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var geocoder = CreateGeocoder(handler, cache);

        await Assert.ThrowsAsync<RequestValidationException>(() => geocoder.GeocodeAsync(TestAddress(), "Test Sokak", "Floor 1 Flat 2"));
        await Assert.ThrowsAsync<RequestValidationException>(() => geocoder.GeocodeAsync(TestAddress(), "Test Sokak", "Floor 2 Flat 3"));

        Assert.Equal(3, handler.RequestCount);
    }

    [Fact]
    public async Task Geocoder_reserves_rate_limit_slot_when_http_fails()
    {
        var clock = new RecordingDelayTimeProvider();
        var requestedAt = new List<DateTimeOffset>();
        var handler = new RoutingHttpMessageHandler(_ =>
        {
            requestedAt.Add(clock.GetUtcNow());
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://geocoder.test/") };
        var geocoder = new NominatimAddressGeocoder(client, cache, clock);

        await Assert.ThrowsAsync<HttpRequestException>(() => geocoder.GeocodeAsync(TestAddress(), "Test Sokak", "First"));
        await Assert.ThrowsAsync<HttpRequestException>(() => geocoder.GeocodeAsync(TestAddress(), "Test Sokak", "Second"));

        Assert.Equal(2, requestedAt.Count);
        Assert.True(requestedAt[1] - requestedAt[0] >= TimeSpan.FromSeconds(1));
        Assert.Contains(clock.Delays, delay => delay >= TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Geocoder_accepts_raw_street_variant_before_using_neighborhood_centroid()
    {
        var queries = new List<string>();
        var handler = new RoutingHttpMessageHandler(request =>
        {
            queries.Add(Query(request));
            return queries.Count == 2 ? GeocodedJson("237nolu sok.") : Json("[]");
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());

        await CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), "237 nolu sokak", "Private");

        Assert.Equal(2, queries.Count);
        Assert.StartsWith("237 nolu sokak, Burgazada", queries[1]);
    }

    [Fact]
    public async Task Geocoder_rejects_a_wrong_road_instead_of_accepting_it_as_neighborhood_centroid()
    {
        var handler = new RoutingHttpMessageHandler(_ => GeocodedJson("Başka Sokak"));
        using var cache = new MemoryCache(new MemoryCacheOptions());

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), "Test Sokak", "Private"));

        Assert.Equal(3, handler.RequestCount);
    }

    [Theory]
    [InlineData("237 nolu cadde", "237. Caddesi", "237. Cadde")]
    [InlineData("237. CADDE", "237. Caddesi", "237. Cadde")]
    [InlineData("237nolu sok.", "237. Sokağı", "237. Sokak")]
    public async Task Geocoder_matches_numbered_street_suffix_inflections(string input, string road, string normalized)
    {
        string? query = null;
        var handler = new RoutingHttpMessageHandler(request =>
        {
            query = Query(request);
            return GeocodedJson(road);
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());

        await CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), input, "Private");

        Assert.StartsWith($"{normalized},", query);
        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData("building", "residential")]
    [InlineData("amenity", "cafe")]
    [InlineData("highway", "residential")]
    public async Task Geocoder_does_not_accept_pois_or_buildings_as_neighborhood_fallback(string category, string type)
    {
        var handler = new RoutingHttpMessageHandler(_ => Json(JsonSerializer.Serialize(new[]
        {
            new { lat = "40.879", lon = "29.07", display_name = "Synthetic non-neighborhood result", category, type,
                address = new { country_code = "tr", province = "İstanbul", county = "Adalar", suburb = "Burgazada" } }
        })));
        using var cache = new MemoryCache(new MemoryCacheOptions());

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), "Test Sokak", "Private"));
    }

    [Fact]
    public async Task Geocoder_accepts_matching_neighborhood_administrative_boundary_fallback()
    {
        var handler = new RoutingHttpMessageHandler(_ => Json("""
            [{"lat":"40.879","lon":"29.07","display_name":"Synthetic neighborhood boundary",
              "name":"Burgazada Mahallesi","category":"boundary","type":"administrative","addresstype":"suburb",
              "address":{"country_code":"tr","province":"İstanbul","county":"Adalar","suburb":"Burgazada"}}]
            """));
        using var cache = new MemoryCache(new MemoryCacheOptions());

        await CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), "Test Sokak", "Private");

        Assert.Equal(3, handler.RequestCount);
    }

    [Fact]
    public async Task Geocoder_uses_explicit_neighborhood_fallback_when_street_is_not_in_response()
    {
        var queries = new List<string>();
        var handler = new RoutingHttpMessageHandler(request =>
        {
            queries.Add(Query(request));
            return GeocodedJson(null);
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());

        await CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), "Test Sokak", "Private");

        Assert.Equal(3, queries.Count);
        Assert.Equal("Burgazada, Adalar, İstanbul, Türkiye", queries[2]);
    }

    [Fact]
    public async Task Geocoder_accepts_province_iso_and_quarter_evidence_for_central_district()
    {
        var handler = new RoutingHttpMessageHandler(_ => Json("""
            [{"lat":"40.879","lon":"29.07","display_name":"Synthetic quarter",
              "address":{"country_code":"tr","ISO3166-2-lvl4":"TR-34",
                "city":"İstanbul Merkez","quarter":"Örnek","road":"Test Sokak"}}]
            """));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var address = new CanonicalBusinessAddress(34, "İstanbul", 1, "Merkez", 2, "Örnek");

        await CreateGeocoder(handler, cache).GeocodeAsync(address, "Test Sokak", "Private");

        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task Geocoder_accepts_region_state_with_authoritative_province_and_iso()
    {
        var handler = new RoutingHttpMessageHandler(_ => Json("""
            [{"lat":"40.879","lon":"29.07","display_name":"Synthetic region labels",
              "address":{"country_code":"tr","ISO3166-2-lvl4":"TR-34","province":"İstanbul",
                "state":"Marmara Bölgesi","county":"Adalar","suburb":"Burgazada","road":"Test Sokak"}}]
            """));
        using var cache = new MemoryCache(new MemoryCacheOptions());

        await CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), "Test Sokak", "Private");

        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task Geocoder_does_not_treat_neighborhood_city_district_label_as_conflicting_district()
    {
        var handler = new RoutingHttpMessageHandler(_ => Json("""
            [{"lat":"40.879","lon":"29.07","display_name":"Synthetic city district labels",
              "address":{"country_code":"tr","province":"İstanbul","county":"Adalar",
                "city":"İstanbul","city_district":"Burgazada","road":"Test Sokak"}}]
            """));
        using var cache = new MemoryCache(new MemoryCacheOptions());

        await CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), "Test Sokak", "Private");

        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData("county", "Başka İlçe")]
    [InlineData("city", "Başka İlçe")]
    [InlineData("town", "Başka İlçe")]
    public async Task Geocoder_rejects_wrong_district_for_same_neighborhood_in_central_district(string field, string value)
    {
        var handler = new RoutingHttpMessageHandler(_ =>
            GeocodedJson("Test Sokak", "Örnek", district: "Merkez", overrideField: field, overrideValue: value));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var address = new CanonicalBusinessAddress(34, "İstanbul", 1, "Merkez", 2, "Örnek");

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            CreateGeocoder(handler, cache).GeocodeAsync(address, "Test Sokak", "Private"));
    }

    [Theory]
    [InlineData("city")]
    [InlineData("town")]
    public async Task Geocoder_rejects_conflicting_city_or_town_when_it_represents_noncentral_district(string field)
    {
        var handler = new RoutingHttpMessageHandler(_ =>
            GeocodedJson("Test Sokak", overrideField: field, overrideValue: "Başka İlçe"));
        using var cache = new MemoryCache(new MemoryCacheOptions());

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), "Test Sokak", "Private"));
    }

    [Fact]
    public async Task Geocoder_requires_central_district_evidence_not_just_a_matching_province_and_neighborhood()
    {
        var handler = new RoutingHttpMessageHandler(_ => Json("""
            [{"lat":"40.879","lon":"29.07","display_name":"Synthetic incomplete hierarchy",
              "address":{"country_code":"tr","province":"İstanbul","suburb":"Örnek","road":"Test Sokak"}}]
            """));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var address = new CanonicalBusinessAddress(34, "İstanbul", 1, "Merkez", 2, "Örnek");

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            CreateGeocoder(handler, cache).GeocodeAsync(address, "Test Sokak", "Private"));
    }

    [Fact]
    public async Task Geocoder_rejects_results_with_missing_essential_locality_context()
    {
        var handler = new RoutingHttpMessageHandler(_ => Json("""
            [{"lat":"40.879","lon":"29.07","display_name":"Burgazada, İstanbul",
              "address":{"country_code":"tr","road":"Test Sokak"}}]
            """));
        using var cache = new MemoryCache(new MemoryCacheOptions());

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            CreateGeocoder(handler, cache).GeocodeAsync(TestAddress(), "Test Sokak", "Private"));
    }

    [Fact]
    public async Task Providers_preserve_external_http_failures()
    {
        var handler = new RoutingHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://provider.test/") };
        var catalog = new TurkiyeAddressCatalogClient(httpClient, cache);
        var geocoder = new NominatimAddressGeocoder(
            httpClient,
            cache,
            new SteppingTimeProvider());
        var address = new Ayarla.Application.Models.BusinessLocation.CanonicalBusinessAddress(
            34,
            "İstanbul",
            1103,
            "Adalar",
            40139,
            "Burgazada");

        await Assert.ThrowsAsync<HttpRequestException>(() => catalog.GetProvincesAsync());
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            geocoder.GeocodeAsync(address, "Kalpazankaya Sokak", "No 1"));
    }

    [Theory]
    [InlineData("catalog")]
    [InlineData("geocoder")]
    public async Task Providers_cancel_in_flight_http_requests(string provider)
    {
        using var source = new CancellationTokenSource();
        var started = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new AsyncRoutingHttpMessageHandler(async (_, token) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Json("[]");
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://provider.test/") };

        var result = CallProvider(provider, client, cache, source.Token);
        await started.Task;
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => result);
        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData("catalog")]
    [InlineData("geocoder")]
    public async Task Providers_preserve_malformed_json_for_safe_endpoint_mapping(string provider)
    {
        var handler = new RoutingHttpMessageHandler(_ => Json("{invalid-json"));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://provider.test/") };

        await Assert.ThrowsAsync<JsonException>(() =>
            CallProvider(provider, client, cache, CancellationToken.None));
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task Geocoder_cancellation_while_waiting_for_request_gate_does_not_leak_gate()
    {
        using var firstSource = new CancellationTokenSource();
        using var waitingSource = new CancellationTokenSource();
        var firstRequestStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var requestCount = 0;
        var handler = new AsyncRoutingHttpMessageHandler(async (_, token) =>
        {
            if (Interlocked.Increment(ref requestCount) == 1)
            {
                firstRequestStarted.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return GeocodedJson("Test Sokak");
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://geocoder.test/") };
        var geocoder = new NominatimAddressGeocoder(client, cache, new SteppingTimeProvider());
        var address = TestAddress();

        var first = geocoder.GeocodeAsync(address, "Test Sokak", "No 1", firstSource.Token);
        await firstRequestStarted.Task;
        var waiting = geocoder.GeocodeAsync(address, "Test Sokak", "No 2", waitingSource.Token);
        Assert.False(waiting.IsCompleted);
        waitingSource.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.Equal(1, handler.RequestCount);

        firstSource.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        var retry = await geocoder.GeocodeAsync(address, "Test Sokak", "No 3");

        Assert.Equal(40.879, retry.Latitude);
        Assert.Equal(2, handler.RequestCount);
    }

    private static Task CallProvider(
        string provider,
        HttpClient client,
        IMemoryCache cache,
        CancellationToken token) => provider switch
        {
            "catalog" => new TurkiyeAddressCatalogClient(client, cache).GetProvincesAsync(token),
            "geocoder" => new NominatimAddressGeocoder(client, cache, new SteppingTimeProvider())
                .GeocodeAsync(TestAddress(), "Test Sokak", "No 1", token),
            _ => throw new NotSupportedException()
        };

    private static Ayarla.Application.Models.BusinessLocation.CanonicalBusinessAddress TestAddress() =>
        new(34, "İstanbul", 1103, "Adalar", 40139, "Burgazada");

    private static NominatimAddressGeocoder CreateGeocoder(HttpMessageHandler handler, IMemoryCache cache) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://geocoder.test/") }, cache, new SteppingTimeProvider());

    private static string Query(HttpRequestMessage request) =>
        Uri.UnescapeDataString(request.RequestUri!.Query.Split('&')
            .Single(part => part.StartsWith("q=", StringComparison.Ordinal))[2..]);

    private static HttpResponseMessage GeocodedJson(
        string? road,
        string neighborhood = "Burgazada",
        string province = "İstanbul",
        string district = "Adalar",
        string? overrideField = null,
        string? overrideValue = null,
        string latitude = "40.879",
        string longitude = "29.07")
    {
        var address = new Dictionary<string, string>
        {
            ["country_code"] = "tr",
            ["province"] = province,
            ["county"] = district,
            ["suburb"] = neighborhood
        };
        if (road is not null) address["road"] = road;
        if (district == "Merkez")
        {
            address["city"] = $"{province} Merkez";
            address["ISO3166-2-lvl4"] = "TR-34";
        }
        if (overrideField is not null) address[overrideField] = overrideValue!;
        return Json(JsonSerializer.Serialize(new[]
        {
            new { lat = latitude, lon = longitude, display_name = "Synthetic address", name = road ?? neighborhood,
                category = road is null ? "place" : "highway", type = road is null ? "suburb" : "residential", address }
        }));
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private sealed class RoutingHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _route;

        public RoutingHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> route)
        {
            _route = route;
        }

        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(_route(request));
        }
    }

    private sealed class AsyncRoutingHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> route)
        : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            return route(request, cancellationToken);
        }
    }

    private sealed class SteppingTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            new(Interlocked.Add(ref _providerUtcTicks, TimeSpan.TicksPerDay), TimeSpan.Zero);
    }

    private sealed class RecordingDelayTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(Interlocked.Add(ref _providerUtcTicks, TimeSpan.TicksPerDay), TimeSpan.Zero);
        public List<TimeSpan> Delays { get; } = [];

        public override DateTimeOffset GetUtcNow() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Delays.Add(dueTime);
            _now = _now.Add(dueTime);
            Interlocked.Add(ref _providerUtcTicks, dueTime.Ticks);
            return new Timer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }
}
