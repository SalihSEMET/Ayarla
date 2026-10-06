using Ayarla.Application.Interfaces.Notifications;
using Ayarla.WebAPI.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Ayarla.WebAPI.Hubs;

[Authorize]
public sealed class NotificationInboxHub(INotificationPresence presence) : Hub
{
    public const string ReceivedEvent = "NotificationReceived";
    public override async Task OnConnectedAsync()
    {
        presence.Connect(Context.User!.GetRequiredUserId(), Context.ConnectionId);
        await base.OnConnectedAsync();
    }
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        presence.Disconnect(Context.User!.GetRequiredUserId(), Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
