using Ayarla.Application.Models.Notifications;

namespace Ayarla.Application.Interfaces.Notifications;

public interface IUserPushNotificationGateway
{
    Task SendAsync(
        UserPushNotification notification,
        CancellationToken cancellationToken = default);
}
