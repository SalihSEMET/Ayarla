using System.ComponentModel.DataAnnotations;
using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.Appointment;

public sealed record RescheduleAppointmentDto(Guid RequestId, DateTimeOffset StartAt,
    [property: Required] string ExpectedVersion, [property: Required, StringLength(500, MinimumLength = 3)] string Reason);
public sealed record WalkInAppointmentDto(Guid RequestId, Guid EmployeeId, Guid EmployeeServiceId,
    DateTimeOffset StartAt, [property: Required, EmailAddress, StringLength(320)] string CustomerEmail,
    [property: StringLength(1000)] string? CustomerNote);
public sealed record CalendarAppointmentDto(Guid Id, Guid EmployeeId, Guid ServiceId, string CustomerName,
    string EmployeeName, string ServiceName, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    AppointmentStatus Status, string Version, bool CanReschedule, decimal? Price,
    IReadOnlyList<AppointmentLifecycleAction> AllowedActions);
public sealed record CalendarResultDto(string TimeZoneId, IReadOnlyList<CalendarAppointmentDto> Appointments);
public sealed record AppointmentCalendarFileDto(string FileName, string Content);
