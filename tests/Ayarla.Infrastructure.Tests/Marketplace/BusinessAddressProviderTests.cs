using System.Net;
using System.Text;
using Ayarla.Application.Exceptions;
using Ayarla.Infrastructure.Services;
using Microsoft.Extensions.Caching.Memory;

namespace Ayarla.Infrastructure.Tests.Marketplace;

public sealed class BusinessAddressProviderTests
{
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
              "address":{"country_code":"tr"}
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

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            geocoder.GeocodeAsync(address, "Bilinmeyen Sokak", "Geçersiz adres"));

        Assert.Equal(3, handler.RequestCount);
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

    private sealed class SteppingTimeProvider : TimeProvider
    {
        private static long _utcTicks = DateTimeOffset.UtcNow.AddYears(1).Ticks;

        public override DateTimeOffset GetUtcNow() =>
            new(Interlocked.Add(ref _utcTicks, TimeSpan.TicksPerDay), TimeSpan.Zero);
    }
}
