namespace Ayarla.Application.Models.BusinessLocation;

public sealed record CanonicalBusinessAddress(
    int ProvinceId,
    string ProvinceName,
    int DistrictId,
    string DistrictName,
    int NeighborhoodId,
    string NeighborhoodName);
