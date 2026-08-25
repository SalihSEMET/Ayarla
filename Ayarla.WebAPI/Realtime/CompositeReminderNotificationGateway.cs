using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;

namespace Ayarla.WebAPI.Realtime;

public sealed class CompositeReminderNotificationGateway : IReminderNotificationGateway
{
    private readonly SignalRReminderNotificationGateway _signalR;
    private readonly IUserPushNotificationGateway _push;

    public CompositeReminderNotificationGateway(
        SignalRReminderNotificationGateway signalR,
        IUserPushNotificationGateway push)
    {
        _signalR = signalR;
        _push = push;
    }

    public async Task SendAsync(
        AppointmentReminderNotification notification,
        CancellationToken cancellationToken = default)
    {
        await _signalR.SendAsync(notification, cancellationToken);
        await _push.SendAsync(
            new UserPushNotification(
                notification.RecipientUserId,
                "Randevu hatırlatması",
                $"{notification.BusinessName} randevun yaklaşıyor.",
                new Dictionary<string, string>
                {
                    ["type"] = "appointment-reminder",
                    ["appointmentId"] = notification.AppointmentId.ToString(),
                    ["businessId"] = notification.BusinessId.ToString(),
                    ["url"] = "/customer/appointments"
                },
                notification.IdempotencyKey),
            cancellationToken);
    }
}
