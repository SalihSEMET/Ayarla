using System.ComponentModel.DataAnnotations;
using Ayarla.Domain.Enums;
using Ayarla.Domain.Entities.Tenant;

namespace Ayarla.Application.DTOs.Business;

public sealed record WeeklyDayDto([property: Range(0, 6)] int DayOfWeek, TimeOnly StartsAt, TimeOnly EndsAt);
public sealed record ScheduleTemplateDto(Guid Id, Guid EmployeeId, string Name, IReadOnlyList<WeeklyDayDto> Days);
public sealed record SaveScheduleTemplateDto(Guid EmployeeId, [property: Required, StringLength(100, MinimumLength = 2)] string Name,
    [property: Required, MinLength(1), MaxLength(21)] List<WeeklyDayDto> Days);
public sealed record ApplyScheduleTemplateDto(Guid TemplateId, DateOnly FromDate, DateOnly ToDate, bool ReplaceExisting = false);
public sealed record CopyScheduleWeekDto(Guid EmployeeId, DateOnly SourceWeek, DateOnly TargetWeek, bool ReplaceExisting = false);
public sealed record BulkScheduleDto(Guid EmployeeId, DateOnly FromDate, DateOnly ToDate,
    [property: Required, MaxLength(500)] List<DatedScheduleDto> Windows);
public sealed record DatedScheduleDto(DateOnly Date, TimeOnly StartsAt, TimeOnly EndsAt);
public sealed record AvailabilityExceptionDto(Guid Id, Guid? EmployeeId, AvailabilityExceptionKind Kind,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Reason);
public sealed record CreateAvailabilityExceptionDto(Guid? EmployeeId, AvailabilityExceptionKind Kind,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, [property: Required, StringLength(500, MinimumLength = 3)] string Reason);
public sealed record StaffOperationsAccessDto(Guid TenantId, Guid BusinessId, string BusinessName, string TimeZoneId,
    bool IsOwner, BusinessPermission Permissions);
public sealed record StaffPermissionDto(Guid EmployeeId, string Name, BusinessPermission Permissions);
public sealed record UpdateStaffPermissionDto(BusinessPermission Permissions);
public sealed record OperationsEmployeeDto(Guid Id, string Name);
public sealed record OperationsServiceDto(Guid Id, string Name, int DurationInMinutes);
public sealed record OperationsFinanceDto(int AppointmentCount, int CompletedCount, decimal CompletedRevenue);
