using Ayarla.Application.DTOs.Discovery;

namespace Ayarla.Application.Interfaces.Services;

public interface IDiscoveryManager
{
    Task<List<PublicBusinessDto>> GetAllBusinessesAsync(string? city =null);
    Task<List<PublicEmployeeDto>> GetEmployeesByTenantAsync(Guid tenantId);
    Task<List<PublicServiceDto>> GetServicesByTenantAsync(Guid tenantId);
}