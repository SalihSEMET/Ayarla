using System.Net.Http.Json;
using Ayarla.Application.DTOs.BusinessLocation;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.BusinessLocation;
using Microsoft.Extensions.Caching.Memory;

namespace Ayarla.Infrastructure.Services;

public sealed class TurkiyeAddressCatalogClient : IBusinessAddressCatalog
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(24);
    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;

    public TurkiyeAddressCatalogClient(HttpClient httpClient, IMemoryCache cache)
    {
        _httpClient = httpClient;
        _cache = cache;
    }

    public async Task<IReadOnlyList<AddressOptionDto>> GetProvincesAsync(
        CancellationToken cancellationToken = default) =>
        (await GetResourcesAsync(
            "business-addresses:provinces",
            "v2/provinces?limit=100&fields=id,name",
            cancellationToken))
        .Select(ToOption)
        .ToArray();

    public async Task<IReadOnlyList<AddressOptionDto>> GetDistrictsAsync(
        int provinceId,
        CancellationToken cancellationToken = default)
    {
        ValidatePositiveId(provinceId, nameof(provinceId));
        return (await GetDistrictResourcesAsync(provinceId, cancellationToken))
            .Select(ToOption)
            .ToArray();
    }

    public async Task<IReadOnlyList<AddressOptionDto>> GetNeighborhoodsAsync(
        int districtId,
        CancellationToken cancellationToken = default)
    {
        ValidatePositiveId(districtId, nameof(districtId));
        return (await GetNeighborhoodResourcesAsync(districtId, cancellationToken))
            .Select(ToOption)
            .ToArray();
    }

    public async Task<CanonicalBusinessAddress> ResolveAsync(
        int provinceId,
        int districtId,
        int neighborhoodId,
        CancellationToken cancellationToken = default)
    {
        var province = (await GetResourcesAsync(
                "business-addresses:provinces",
                "v2/provinces?limit=100&fields=id,name",
                cancellationToken))
            .SingleOrDefault(item => item.Id == provinceId)
            ?? throw new RequestValidationException(
                "Seçilen şehir adres kataloğunda bulunamadı.");
        var district = (await GetDistrictResourcesAsync(provinceId, cancellationToken))
            .SingleOrDefault(item => item.Id == districtId && item.ProvinceId == provinceId)
            ?? throw new RequestValidationException("Seçilen ilçe şehre bağlı değil.");
        var neighborhood = (await GetNeighborhoodResourcesAsync(districtId, cancellationToken))
            .SingleOrDefault(item =>
                item.Id == neighborhoodId &&
                item.DistrictId == districtId &&
                item.ProvinceId == provinceId)
            ?? throw new RequestValidationException("Seçilen mahalle ilçeye bağlı değil.");

        return new CanonicalBusinessAddress(
            province.Id,
            province.Name,
            district.Id,
            district.Name,
            neighborhood.Id,
            neighborhood.Name);
    }

    private Task<IReadOnlyList<CatalogResource>> GetDistrictResourcesAsync(
        int provinceId,
        CancellationToken cancellationToken) =>
        GetResourcesAsync(
            $"business-addresses:districts:{provinceId}",
            $"v2/districts?provinceId={provinceId}&limit=1000&fields=id,name,provinceId",
            cancellationToken);

    private Task<IReadOnlyList<CatalogResource>> GetNeighborhoodResourcesAsync(
        int districtId,
        CancellationToken cancellationToken) =>
        GetResourcesAsync(
            $"business-addresses:neighborhoods:{districtId}",
            $"v2/neighborhoods?districtId={districtId}&limit=1000&fields=id,name,districtId,provinceId",
            cancellationToken);

    private async Task<IReadOnlyList<CatalogResource>> GetResourcesAsync(
        string cacheKey,
        string relativeUrl,
        CancellationToken cancellationToken)
    {
        if (_cache.TryGetValue(cacheKey, out IReadOnlyList<CatalogResource>? cached) &&
            cached is not null)
        {
            return cached;
        }

        var response = await _httpClient.GetFromJsonAsync<CatalogEnvelope>(
            relativeUrl,
            cancellationToken)
            ?? throw new HttpRequestException("Adres kataloğu boş bir yanıt döndürdü.");
        var resources = response.Data
            .Where(item => item.Id > 0 && !string.IsNullOrWhiteSpace(item.Name))
            .OrderBy(item => item.Name, StringComparer.Create(
                new System.Globalization.CultureInfo("tr-TR"),
                ignoreCase: true))
            .ToArray();
        _cache.Set(cacheKey, resources, CacheLifetime);
        return resources;
    }

    private static AddressOptionDto ToOption(CatalogResource resource) => new()
    {
        Id = resource.Id,
        Name = resource.Name
    };

    private static void ValidatePositiveId(int value, string parameterName)
    {
        if (value <= 0)
        {
            throw new RequestValidationException(
                $"{parameterName} için adres kimliği pozitif olmalıdır.");
        }
    }

    private sealed class CatalogEnvelope
    {
        public CatalogResource[] Data { get; init; } = [];
    }

    private sealed class CatalogResource
    {
        public int Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public int? ProvinceId { get; init; }
        public int? DistrictId { get; init; }
    }
}
