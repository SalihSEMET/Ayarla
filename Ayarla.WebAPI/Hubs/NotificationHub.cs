using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Ayarla.WebAPI.Hubs;

[Authorize(Policy = AuthorizationPolicies.Customer)]
public sealed class NotificationHub : Hub
{
    public const string AppointmentReminderReceivedEvent = "AppointmentReminderReceived";
}
