using System.Collections.Concurrent;
using System.Text.Json;
using Ayarla.Application.DTOs.Notifications;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;
using Ayarla.WebAPI.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Ayarla.WebAPI.Realtime;

public sealed class NotificationInboxRealtimeGateway(IHubContext<NotificationInboxHub> hub,
    SignalRReminderNotificationGateway reminders, LiveRealtimeSessions sessions) : INotificationRealtimeGateway
{
    public async Task SendAsync(NotificationInboxDto notification, string dataJson, CancellationToken cancellationToken)
    {
        var recipients = await sessions.RecipientsAsync<NotificationInboxHub>(notification.RecipientUserId, null, cancellationToken);
        if (recipients.Count > 0)
            await hub.Clients.Clients(recipients).SendAsync(NotificationInboxHub.ReceivedEvent, notification, cancellationToken);
        using var document = JsonDocument.Parse(dataJson);
        if (document.RootElement.TryGetProperty("reminder", out var reminder))
        {
            var legacy = reminder.Deserialize<AppointmentReminderNotification>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (legacy is not null) await reminders.SendAsync(legacy with { AllowDevicePresentation = notification.AllowDevicePresentation }, cancellationToken);
        }
    }
}

// Single-process presence; a distributed presence store belongs to the scaling step.
public sealed class NotificationPresence : INotificationPresence
{
    private readonly ConcurrentDictionary<string, Guid> _connections = new();
    public bool IsOnline(Guid userId) => _connections.Values.Contains(userId);
    public void Connect(Guid userId, string connectionId) => _connections[connectionId] = userId;
    public void Disconnect(Guid userId, string connectionId) => _connections.TryRemove(connectionId, out _);
}
