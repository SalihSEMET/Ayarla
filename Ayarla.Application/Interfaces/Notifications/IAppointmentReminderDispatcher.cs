namespace Ayarla.Application.Interfaces.Notifications;

public interface IAppointmentReminderDispatcher
{
    Task DispatchAsync(Guid reminderId, CancellationToken cancellationToken = default);
}
