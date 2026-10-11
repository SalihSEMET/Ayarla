using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;
using Ayarla.WebAPI.Hubs;
using Microsoft.AspNetCore.SignalR;
using Ayarla.Application.Interfaces;

namespace Ayarla.WebAPI.Realtime;

public sealed class SignalRReminderNotificationGateway : IReminderNotificationGateway
{
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly LiveRealtimeSessions _sessions;
    private readonly IDemoWorkspace? _workspace;

    public SignalRReminderNotificationGateway(IHubContext<NotificationHub> hubContext, LiveRealtimeSessions sessions, IDemoWorkspace? workspace = null)
    {
        _hubContext = hubContext;
        _sessions = sessions;
        _workspace = workspace;
    }

    public async Task SendAsync(
        AppointmentReminderNotification notification,
        CancellationToken cancellationToken = default)
    {
        var recipients = await _sessions.RecipientsAsync<NotificationHub>(notification.RecipientUserId, null, cancellationToken, _workspace?.Id);
        if (recipients.Count == 0) return;
        await _hubContext.Clients
            .Clients(recipients)
            .SendAsync(
                NotificationHub.AppointmentReminderReceivedEvent,
                notification,
                cancellationToken);
    }
}
