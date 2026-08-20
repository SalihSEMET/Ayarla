using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;
using Ayarla.WebAPI.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Ayarla.WebAPI.Realtime;

public sealed class SignalRReminderNotificationGateway : IReminderNotificationGateway
{
    private readonly IHubContext<NotificationHub> _hubContext;

    public SignalRReminderNotificationGateway(IHubContext<NotificationHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task SendAsync(
        AppointmentReminderNotification notification,
        CancellationToken cancellationToken = default) =>
        _hubContext.Clients
            .User(notification.RecipientUserId.ToString())
            .SendAsync(
                NotificationHub.AppointmentReminderReceivedEvent,
                notification,
                cancellationToken);
}
