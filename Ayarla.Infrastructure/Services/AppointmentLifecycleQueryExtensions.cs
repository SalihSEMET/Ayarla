using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;

namespace Ayarla.Infrastructure.Services;

internal static class AppointmentLifecycleQueryExtensions
{
    public static IQueryable<Appointment> WhereActiveLifecycle(
        this IQueryable<Appointment> appointments) =>
        appointments.Where(appointment =>
            appointment.IsActive &&
            (appointment.Status == AppointmentStatus.Pending ||
             appointment.Status == AppointmentStatus.Approved ||
             appointment.Status == AppointmentStatus.CheckedIn ||
             appointment.Status == AppointmentStatus.InProgress));

    public static IQueryable<Appointment> WhereProtectedFromDeactivation(
        this IQueryable<Appointment> appointments,
        DateTime evaluatedAtUtc)
    {
        if (evaluatedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(
                "Deactivation evaluation timestamp must use UTC.",
                nameof(evaluatedAtUtc));
        }

        return appointments.Where(appointment =>
            appointment.IsActive &&
            (((appointment.Status == AppointmentStatus.Pending ||
               appointment.Status == AppointmentStatus.Approved) &&
              appointment.ReservedUntilUtc > evaluatedAtUtc) ||
             appointment.Status == AppointmentStatus.CheckedIn ||
             appointment.Status == AppointmentStatus.InProgress));
    }
}
