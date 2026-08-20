namespace Ayarla.Application.Interfaces.Notifications;

public interface IAppointmentReminderJobScheduler
{
    string Schedule(Guid reminderId, DateTimeOffset dueAtUtc);
}
