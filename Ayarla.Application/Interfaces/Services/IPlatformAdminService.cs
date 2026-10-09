using Ayarla.Application.DTOs.Admin;
using Ayarla.Application.DTOs.Common;

namespace Ayarla.Application.Interfaces.Services;

public interface IPlatformAdminService
{
    Task<PlatformSummaryDto> GetSummaryAsync();
    Task<IReadOnlyList<PlatformBusinessDto>> GetBusinessesAsync();
    Task<CursorPageDto<PlatformBusinessDto>> GetBusinessesPageAsync(
        CursorPageRequestDto request, string? search, CancellationToken cancellationToken = default);
}
