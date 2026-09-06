using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;

namespace Ayarla.Infrastructure.Services;

internal static class AppointmentLifecyclePolicy
{
    public static DateTime GetCustomerCancelUntilUtc(
        Appointment appointment,
        AppointmentLifecycleOptions options) =>
        appointment.StartAtUtc.AddMinutes(-options.CustomerCancellationCutoffMinutes);

    public static bool CanCustomerCancel(
        Appointment appointment,
        DateTime evaluatedAtUtc,
        AppointmentLifecycleOptions options) =>
        (appointment.Status is AppointmentStatus.Pending or AppointmentStatus.Approved) &&
        evaluatedAtUtc < GetCustomerCancelUntilUtc(appointment, options);

    public static IReadOnlyList<AppointmentLifecycleAction> GetStaffAllowedActions(
        Appointment appointment,
        DateTime evaluatedAtUtc,
        AppointmentNoShowOptions noShowOptions) =>
        appointment.GetAllowedActions(
            evaluatedAtUtc,
            TimeSpan.FromMinutes(noShowOptions.GracePeriodMinutes));

    public static TenantAppointmentDto ToStaffDto(
        Appointment appointment,
        DateTime evaluatedAtUtc,
        AppointmentLifecycleOptions lifecycleOptions,
        AppointmentNoShowOptions noShowOptions) => new()
    {
        Id = appointment.Id,
        CustomerName = appointment.Customer.FirstName + " " + appointment.Customer.LastName,
        EmployeeName = appointment.Employee.User.FirstName + " " +
            appointment.Employee.User.LastName,
        ServiceName = appointment.EmployeeService.ServiceName,
        StartAtUtc = appointment.StartAtUtc,
        EndAtUtc = appointment.EndAtUtc,
        Status = appointment.Status,
        StatusReason = appointment.StatusReason,
        StatusReasonNote = appointment.StatusReasonNote,
        StatusChangedAtUtc = appointment.StatusChangedAtUtc,
        ApprovalDeadlineAtUtc = appointment.ApprovalDeadlineAtUtc,
        CancelUntilUtc = GetCustomerCancelUntilUtc(appointment, lifecycleOptions),
        AllowedActions = GetStaffAllowedActions(appointment, evaluatedAtUtc, noShowOptions),
        TotalPrice = appointment.TotalPrice,
        CustomerNote = appointment.CustomerNote
    };
}
