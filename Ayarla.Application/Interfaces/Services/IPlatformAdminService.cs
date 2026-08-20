using Ayarla.Application.DTOs.Admin;

namespace Ayarla.Application.Interfaces.Services;

public interface IPlatformAdminService
{
    Task<PlatformSummaryDto> GetSummaryAsync();
    Task<IReadOnlyList<PlatformBusinessDto>> GetBusinessesAsync();
}
