using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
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
    private static readonly CultureInfo TurkishCulture = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly Regex NumberedStreet = new(
        @"^(?<number>\d+)\s*\.?\s*(?:(?:no\.?\s*lu|nolu|numaralı|no\.?)\s*)?(?<kind>sokak|sokağı|sok\.?|sk\.?|cadde|caddesi|cad\.?|cd\.?)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));
    private static readonly string[] NeighborhoodSuffixes =
        [" Mahallesi.", " Mahallesi", " Mah.", " Mah", " Mh.", " Mh"];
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
        // Floor/flat instructions are saved locally, but are not useful geocoding terms
        // and must not be disclosed to the public map provider.
        var rawStreet = NormalizeWhitespace(street);
        var normalizedStreet = NormalizeStreet(rawStreet);
        var neighborhood = NormalizeNeighborhood(address.NeighborhoodName);
        var locality = JoinAddress(
            IsCentralDistrict(address.DistrictName) ? null : address.DistrictName,
            address.ProvinceName,
            "Türkiye");
        var streetChanged = !SameName(rawStreet, normalizedStreet);
        var candidates = new[]
        {
            new SearchCandidate(JoinAddress(normalizedStreet, neighborhood, locality), normalizedStreet),
            new SearchCandidate(
                streetChanged
                    ? JoinAddress(rawStreet, neighborhood, locality)
                    : JoinAddress(normalizedStreet, $"{neighborhood} Mahallesi", locality),
                normalizedStreet),
            // Retain the existing neighborhood-centroid fallback explicitly; never
            // accept a district/province centroid as an address match.
            new SearchCandidate(JoinAddress(neighborhood, locality), null)
        }.DistinctBy(candidate => candidate.Query, StringComparer.OrdinalIgnoreCase).Take(3);

        foreach (var candidate in candidates)
        {
            var point = await TryGeocodeAsync(address, candidate, cancellationToken);
            if (point is not null)
            {
                return point;
            }
        }

        throw new RequestValidationException(
            "Adres harita kayıtlarında bulunamadı. Bu, adresin yanlış olduğunu göstermez. " +
            "Sokak adını kontrol edip tekrar dene.");
    }

    private async Task<GeocodedAddressPoint?> TryGeocodeAsync(
        CanonicalBusinessAddress address,
        SearchCandidate candidate,
        CancellationToken cancellationToken)
    {
        // Old cache entries were accepted without locality/coordinate checks.
        var cacheKey = $"business-geocode:v2:{address.ProvinceId}:{address.DistrictId}:" +
            $"{address.NeighborhoodId}:{candidate.Query.ToUpper(TurkishCulture)}";
        if (_cache.TryGetValue(cacheKey, out CachedSearch? cached) && cached is not null)
        {
            return cached.Point;
        }

        await RequestGate.WaitAsync(cancellationToken);
        try
        {
            if (_cache.TryGetValue(cacheKey, out cached) && cached is not null)
            {
                return cached.Point;
            }

            var now = _timeProvider.GetUtcNow();
            var remainingDelay = _lastRequestAtUtc + MinimumRequestInterval - now;
            if (remainingDelay > TimeSpan.Zero)
            {
                await Task.Delay(remainingDelay, _timeProvider, cancellationToken);
            }

            var encodedQuery = Uri.EscapeDataString(candidate.Query);
            // Reserve the slot before sending, including failed/cancelled requests.
            _lastRequestAtUtc = _timeProvider.GetUtcNow();
            var results = await _httpClient.GetFromJsonAsync<NominatimResult[]>(
                $"search?format=jsonv2&addressdetails=1&countrycodes=tr&limit=3&accept-language=tr&q={encodedQuery}",
                cancellationToken) ?? [];
            foreach (var result in results.Take(3))
            {
                if (!MatchesAddress(result.Address, address, candidate.RequiredStreet) ||
                    (candidate.RequiredStreet is null && !IsNeighborhoodResult(result, address)) ||
                    !TryCoordinate(result.Latitude, 90, out var latitude) ||
                    !TryCoordinate(result.Longitude, 180, out var longitude))
                {
                    continue;
                }

                var point = new GeocodedAddressPoint(
                    latitude,
                    longitude,
                    result.DisplayName,
                    OpenStreetMapAttribution);
                _cache.Set(cacheKey, new CachedSearch(point), TimeSpan.FromDays(30));
                return point;
            }
            _cache.Set(cacheKey, new CachedSearch(null), TimeSpan.FromMinutes(5));
            return null;
        }
        finally
        {
            RequestGate.Release();
        }
    }

    private static bool MatchesAddress(
        Dictionary<string, string>? result,
        CanonicalBusinessAddress address,
        string? requiredStreet)
    {
        if (result is null || !result.TryGetValue("country_code", out var country) ||
            !string.Equals(country, "tr", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var expectedProvinceCode = $"TR-{address.ProvinceId:00}";
        var provinceCodes = Values(result, "ISO3166-2-lvl4").ToArray();
        if (provinceCodes.Any(code => !string.Equals(code, expectedProvinceCode, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }
        var provinceNames = Values(result, "province").ToArray();
        if (provinceNames.Any(name => !SameAdministrativeName(name, address.ProvinceName)))
        {
            return false;
        }
        var authoritativeProvince = provinceCodes.Length > 0 || provinceNames.Length > 0;
        var states = Values(result, "state").ToArray();
        var hasProvince = authoritativeProvince ||
            (states.Length > 0
                ? states.All(name => SameAdministrativeName(name, address.ProvinceName))
                : Values(result, "city", "town", "county").Any(name => IsProvinceCity(name, address)));
        if (!hasProvince)
        {
            return false;
        }

        var neighborhood = NormalizeNeighborhood(address.NeighborhoodName);
        if (!Values(result, "neighbourhood", "neighborhood", "suburb", "quarter", "borough", "city_district", "village", "hamlet", "locality")
                .Any(name => SameName(NormalizeNeighborhood(name), neighborhood)))
        {
            return false;
        }

        var districts = Values(result, "district", "county").Concat(
            Values(result, "city_district")
                .Where(name => !SameName(NormalizeNeighborhood(name), neighborhood))).ToArray();
        var cities = Values(result, "city", "town", "municipality").ToArray();
        if (IsCentralDistrict(address.DistrictName))
        {
            if (districts.Any(name => !IsCentralDistrictName(name, address)) ||
                cities.Any(name => !IsProvinceCity(name, address) && !IsCentralDistrictName(name, address)) ||
                !(districts.Any(name => IsCentralDistrictName(name, address)) ||
                    cities.Any(name => IsProvinceCity(name, address) || IsCentralDistrictName(name, address))))
            {
                return false;
            }
        }
        else if (districts.Any(name => !SameAdministrativeName(name, address.DistrictName)) ||
            cities.Any(name => !IsProvinceCity(name, address) && !SameAdministrativeName(name, address.DistrictName)))
        {
            return false;
        }

        return requiredStreet is null || Values(result, "road")
            .Any(road => SameName(NormalizeStreet(road), requiredStreet));
    }

    private static IEnumerable<string> Values(Dictionary<string, string> address, params string[] keys) =>
        keys.Select(key => address.GetValueOrDefault(key))
            .Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value!);

    private static bool IsNeighborhoodResult(NominatimResult result, CanonicalBusinessAddress address)
    {
        var neighborhoodTypes = new[] { "neighbourhood", "neighborhood", "suburb", "quarter", "borough", "village", "hamlet", "locality" };
        var category = string.IsNullOrWhiteSpace(result.Category) ? result.LegacyClass : result.Category;
        var nameMatches = string.IsNullOrWhiteSpace(result.Name) ||
            SameName(NormalizeNeighborhood(result.Name), NormalizeNeighborhood(address.NeighborhoodName));
        if (string.Equals(category, "place", StringComparison.OrdinalIgnoreCase))
        {
            return nameMatches && neighborhoodTypes.Contains(result.Type, StringComparer.OrdinalIgnoreCase);
        }
        return string.Equals(category, "boundary", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(result.Type, "administrative", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(result.Name) && nameMatches &&
            (string.IsNullOrWhiteSpace(result.AddressType) ||
                neighborhoodTypes.Contains(result.AddressType, StringComparer.OrdinalIgnoreCase));
    }

    private static bool TryCoordinate(string value, double maximum, out double coordinate) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out coordinate) &&
        double.IsFinite(coordinate) && coordinate >= -maximum && coordinate <= maximum;

    private static bool IsCentralDistrict(string district) => SameName(district, "Merkez");

    private static bool IsCentralDistrictName(string value, CanonicalBusinessAddress address) =>
        SameAdministrativeName(value, "Merkez") ||
        SameAdministrativeName(value, $"{address.ProvinceName} Merkez");

    private static bool IsProvinceCity(string value, CanonicalBusinessAddress address) =>
        SameAdministrativeName(value, address.ProvinceName) ||
        SameAdministrativeName(value, $"{address.ProvinceName} Merkez");

    private static bool SameAdministrativeName(string first, string second) =>
        SameName(NormalizeAdministrativeName(first), NormalizeAdministrativeName(second));

    private static string NormalizeAdministrativeName(string value)
    {
        var normalized = NormalizeWhitespace(value);
        foreach (var suffix in new[] { " İlçesi", " İli", " Belediyesi" })
        {
            if (normalized.EndsWith(suffix, true, TurkishCulture))
            {
                return normalized[..^suffix.Length].TrimEnd();
            }
        }
        return normalized;
    }

    private static bool SameName(string first, string second) =>
        string.Equals(NormalizeWhitespace(first).ToUpper(TurkishCulture),
            NormalizeWhitespace(second).ToUpper(TurkishCulture), StringComparison.Ordinal);

    private static string NormalizeWhitespace(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string NormalizeNeighborhood(string value)
    {
        var normalized = NormalizeWhitespace(value);
        while (true)
        {
            var suffix = NeighborhoodSuffixes.FirstOrDefault(suffix => normalized.EndsWith(suffix, true, TurkishCulture));
            if (suffix is null) return normalized;
            normalized = normalized[..^suffix.Length].TrimEnd();
        }
    }

    private static string NormalizeStreet(string value)
    {
        var normalized = NormalizeWhitespace(value);
        var match = NumberedStreet.Match(normalized.ToLower(TurkishCulture));
        if (!match.Success) return normalized;
        var kind = match.Groups["kind"].Value;
        var suffix = kind.StartsWith('c') || kind.StartsWith('C') ? "Cadde" : "Sokak";
        return $"{match.Groups["number"].Value}. {suffix}";
    }

    private static string JoinAddress(params string?[] parts) =>
        string.Join(", ", parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => NormalizeWhitespace(part!)));

    private sealed record SearchCandidate(string Query, string? RequiredStreet);

    private sealed record CachedSearch(GeocodedAddressPoint? Point);

    private sealed class NominatimResult
    {
        [JsonPropertyName("lat")]
        public string Latitude { get; init; } = string.Empty;

        [JsonPropertyName("lon")]
        public string Longitude { get; init; } = string.Empty;

        [JsonPropertyName("display_name")]
        public string DisplayName { get; init; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; init; } = string.Empty;

        [JsonPropertyName("category")]
        public string Category { get; init; } = string.Empty;

        [JsonPropertyName("class")]
        public string LegacyClass { get; init; } = string.Empty;

        [JsonPropertyName("type")]
        public string Type { get; init; } = string.Empty;

        [JsonPropertyName("addresstype")]
        public string AddressType { get; init; } = string.Empty;

        [JsonPropertyName("address")]
        public Dictionary<string, string>? Address { get; init; }
    }
}
