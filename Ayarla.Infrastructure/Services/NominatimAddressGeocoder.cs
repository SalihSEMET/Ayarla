using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.BusinessLocation;
using Microsoft.Extensions.Caching.Memory;

namespace Ayarla.Infrastructure.Services;

public sealed class NominatimAddressGeocoder : IAddressGeocoder
{
    public const string OpenStreetMapAttribution = "© OpenStreetMap katkıda bulunanlar";

    private static readonly SemaphoreSlim RequestGate = new(1, 1);
    private static readonly TimeSpan MinimumRequestInterval = TimeSpan.FromSeconds(1);
    private static DateTimeOffset _lastRequestAtUtc = DateTimeOffset.MinValue;
    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;
    private readonly TimeProvider _timeProvider;

    public NominatimAddressGeocoder(
        HttpClient httpClient,
        IMemoryCache cache,
        TimeProvider timeProvider)
    {
        _httpClient = httpClient;
        _cache = cache;
        _timeProvider = timeProvider;
    }

    public async Task<GeocodedAddressPoint> GeocodeAsync(
        CanonicalBusinessAddress address,
        string street,
        string addressDetail,
        CancellationToken cancellationToken = default)
    {
        var candidates = new[]
        {
            $"{addressDetail.Trim()}, {street.Trim()}, {address.NeighborhoodName} Mahallesi, " +
                $"{address.DistrictName}, {address.ProvinceName}, Türkiye",
            $"{street.Trim()}, {address.NeighborhoodName} Mahallesi, {address.DistrictName}, " +
                $"{address.ProvinceName}, Türkiye",
            $"{address.NeighborhoodName} Mahallesi, {address.DistrictName}, " +
                $"{address.ProvinceName}, Türkiye"
        }.Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var candidate in candidates)
        {
            var point = await TryGeocodeAsync(candidate, cancellationToken);
            if (point is not null)
            {
                return point;
            }
        }

        throw new RequestValidationException(
            "Adres harita üzerinde bulunamadı. Cadde, sokak ve adres detayını kontrol et.");
    }

    private async Task<GeocodedAddressPoint?> TryGeocodeAsync(
        string query,
        CancellationToken cancellationToken)
    {
        var cacheKey = $"business-geocode:{query.ToUpperInvariant()}";
        if (_cache.TryGetValue(cacheKey, out GeocodedAddressPoint? cached))
        {
            return cached;
        }

        await RequestGate.WaitAsync(cancellationToken);
        try
        {
            if (_cache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            var now = _timeProvider.GetUtcNow();
            var remainingDelay = _lastRequestAtUtc + MinimumRequestInterval - now;
            if (remainingDelay > TimeSpan.Zero)
            {
                await Task.Delay(remainingDelay, _timeProvider, cancellationToken);
            }

            var encodedQuery = Uri.EscapeDataString(query);
            var results = await _httpClient.GetFromJsonAsync<NominatimResult[]>(
                $"search?format=jsonv2&addressdetails=1&countrycodes=tr&limit=1&accept-language=tr&q={encodedQuery}",
                cancellationToken) ?? [];
            _lastRequestAtUtc = _timeProvider.GetUtcNow();
            var result = results.FirstOrDefault(item =>
                string.Equals(item.Address?.CountryCode, "tr", StringComparison.OrdinalIgnoreCase));
            if (result is null ||
                !double.TryParse(result.Latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude) ||
                !double.TryParse(result.Longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude))
            {
                return null;
            }

            var point = new GeocodedAddressPoint(
                latitude,
                longitude,
                result.DisplayName,
                OpenStreetMapAttribution);
            _cache.Set(cacheKey, point, TimeSpan.FromDays(30));
            return point;
        }
        finally
        {
            RequestGate.Release();
        }
    }

    private sealed class NominatimResult
    {
        [JsonPropertyName("lat")]
        public string Latitude { get; init; } = string.Empty;

        [JsonPropertyName("lon")]
        public string Longitude { get; init; } = string.Empty;

        [JsonPropertyName("display_name")]
        public string DisplayName { get; init; } = string.Empty;

        [JsonPropertyName("address")]
        public NominatimAddress? Address { get; init; }
    }

    private sealed class NominatimAddress
    {
        [JsonPropertyName("country_code")]
        public string CountryCode { get; init; } = string.Empty;
    }
}
