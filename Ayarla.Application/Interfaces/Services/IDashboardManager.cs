using Ayarla.Application.DTOs.Dashboard;

namespace Ayarla.Application.Interfaces.Services;

public interface IDashboardManager
{
    Task<List<TenantAppointmentDto>> GetAppointmentsAsync(Guid tenantId);
    Task<bool> UpdateAppointmentStatusAsync(Guid tenantId, Guid appointmentId, int newStatus);
}