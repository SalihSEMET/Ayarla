using Ayarla.Application.DTOs.Dashboard;

namespace Ayarla.Application.Interfaces.Services;

public interface IDashboardManager
{
    Task<List<TenantAppointmentDto>> GetAppointmentsAsync();
    Task<bool> UpdateAppointmentStatusAsync(Guid appointmentId, int newStatus);
}
