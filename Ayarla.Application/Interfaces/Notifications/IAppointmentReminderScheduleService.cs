namespace Ayarla.Application.Interfaces.Notifications;

public interface IAppointmentReminderScheduleService
{
    Task TryScheduleAsync(
        IReadOnlyCollection<Guid> reminderIds,
        CancellationToken cancellationToken = default);
    Task ReconcileAsync(CancellationToken cancellationToken = default);
}
