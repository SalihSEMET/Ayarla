using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.DTOs.Common;

namespace Ayarla.Application.Interfaces.Services;

public interface IDiscoveryManager
{
    Task<PagedResultDto<PublicBusinessDto>> SearchBusinessesAsync(BusinessSearchRequestDto request);
    Task<PagedResultDto<PublicBusinessDto>> SearchFavoriteBusinessesAsync(
        Guid customerId, BusinessSearchRequestDto request, CancellationToken cancellationToken = default);
    Task<PublicBusinessDetailDto> GetBusinessDetailAsync(Guid businessId);
}
