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
    Task<IReadOnlyList<CustomerAppointmentDto>> GetCustomerAppointmentsAsync(Guid customerId);
    Task CancelCustomerAppointmentAsync(
        Guid customerId,
        Guid appointmentId,
        CancelCustomerAppointmentDto request,
        CancellationToken cancellationToken = default);
}
