using Ayarla.Application.DTOs.Appointment;
using Ayarla.Domain.Enums;

namespace Ayarla.Application.Interfaces.Services;

public interface IAppointmentOperationsManager
{
    Task<CalendarResultDto> GetCalendarAsync(Guid actor, DateOnly from, DateOnly to, Guid? employeeId, AppointmentStatus? status, CancellationToken ct);
    Task RescheduleAsync(Guid actor, Guid appointmentId, bool byCustomer, RescheduleAppointmentDto request, CancellationToken ct);
    Task<Guid> CreateWalkInAsync(Guid actor, WalkInAppointmentDto request, CancellationToken ct);
    Task<IReadOnlyList<AvailableAppointmentSlotDto>> GetRescheduleSlotsAsync(Guid actor, Guid id, bool byCustomer, DateOnly date, CancellationToken ct);
    Task<AppointmentCalendarFileDto> ExportCalendarAsync(Guid actor, Guid id, bool byCustomer, CancellationToken ct);
}
