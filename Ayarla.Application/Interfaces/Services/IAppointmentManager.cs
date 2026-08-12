using Ayarla.Application.DTOs.Appointment;

namespace Ayarla.Application.Interfaces.Services;

public interface IAppointmentManager
{
    Task<List<string>> GetAvailableTimeSlotsAsync(Guid tenantId, Guid employeeId, Guid serviceId, DateTime date);
    Task<Guid> CreateAppointmentAsync(Guid customerId,CreateAppointmentDto request);
}