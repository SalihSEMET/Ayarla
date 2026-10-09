using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Application.DTOs.Common;

namespace Ayarla.Application.Interfaces.Services;

public interface IDashboardManager
{
    Task<List<TenantAppointmentDto>> GetAppointmentsAsync();
    Task<CursorPageDto<TenantAppointmentDto>> GetAppointmentsPageAsync(
        CursorPageRequestDto request, CancellationToken cancellationToken = default);
}
