using Ayarla.Application.DTOs.Appointment;

namespace Ayarla.Application.Interfaces.Services;

public interface IAppointmentManager
{
    Task<List<AvailableAppointmentSlotDto>> GetAvailableTimeSlotsAsync(
        Guid businessId,
        Guid employeeId,
        Guid serviceId,
        DateOnly date);
    Task<Guid> CreateAppointmentAsync(Guid customerId, CreateAppointmentDto request);
}
