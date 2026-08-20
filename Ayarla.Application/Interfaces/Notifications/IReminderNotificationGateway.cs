using Ayarla.Application.Models.Notifications;

namespace Ayarla.Application.Interfaces.Notifications;

public interface IReminderNotificationGateway
{
    Task SendAsync(
        AppointmentReminderNotification notification,
        CancellationToken cancellationToken = default);
}
