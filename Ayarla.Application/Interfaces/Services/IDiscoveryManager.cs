using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.DTOs.Common;

namespace Ayarla.Application.Interfaces.Services;

public interface IDiscoveryManager
{
    Task<PagedResultDto<PublicBusinessDto>> SearchBusinessesAsync(BusinessSearchRequestDto request);
    Task<List<PublicEmployeeDto>> GetEmployeesByTenantAsync(Guid tenantId);
    Task<List<PublicServiceDto>> GetServicesByTenantAsync(Guid tenantId);
}
