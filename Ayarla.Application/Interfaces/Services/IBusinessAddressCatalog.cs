using Ayarla.Application.DTOs.BusinessLocation;
using Ayarla.Application.Models.BusinessLocation;

namespace Ayarla.Application.Interfaces.Services;

public interface IBusinessAddressCatalog
{
    Task<IReadOnlyList<AddressOptionDto>> GetProvincesAsync(
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AddressOptionDto>> GetDistrictsAsync(
        int provinceId,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AddressOptionDto>> GetNeighborhoodsAsync(
        int districtId,
        CancellationToken cancellationToken = default);
    Task<CanonicalBusinessAddress> ResolveAsync(
        int provinceId,
        int districtId,
        int neighborhoodId,
        CancellationToken cancellationToken = default);
}
