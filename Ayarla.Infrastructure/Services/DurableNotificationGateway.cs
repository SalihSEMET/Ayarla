using System.Text.Json;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;
using Ayarla.Infrastructure.Persistence.Contexts;

namespace Ayarla.Infrastructure.Services;

public sealed class DurableNotificationGateway(AppDbContext context, TimeProvider clock) : IUserPushNotificationGateway, IReminderNotificationGateway
{
    public async Task SendAsync(UserPushNotification notification, CancellationToken cancellationToken = default)
    {
        var type = notification.Data.GetValueOrDefault("type") ?? "appointment-status";
        var category = type.StartsWith("queue", StringComparison.Ordinal) ? "queue" : "appointments";
        await context.EnqueueNotificationAsync(notification.RecipientUserId, null, null, category, type,
            notification.Title, notification.Body, notification.Data.GetValueOrDefault("url") ?? "/notifications",
            notification.IdempotencyKey, JsonSerializer.Serialize(notification.Data), clock.GetUtcNow().UtcDateTime, null, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task SendAsync(AppointmentReminderNotification notification, CancellationToken cancellationToken = default)
    {
        await context.EnqueueNotificationAsync(notification.RecipientUserId, null, null, "appointments", "appointment-reminder",
            "Randevu hatırlatması", $"{notification.BusinessName} randevun yaklaşıyor.", "/customer/appointments",
            notification.IdempotencyKey, JsonSerializer.Serialize(new { reminder = notification }, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            clock.GetUtcNow().UtcDateTime, null, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }
}
