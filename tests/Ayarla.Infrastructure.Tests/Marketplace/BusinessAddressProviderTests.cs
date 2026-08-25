using System.Net;
using System.Text;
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
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.ResolveAsync(34, 9999, 40139));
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
            TimeProvider.System);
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
}
