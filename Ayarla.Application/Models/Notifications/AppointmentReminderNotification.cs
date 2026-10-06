using Ayarla.Domain.Enums;

namespace Ayarla.Application.Models.Notifications;

public sealed record AppointmentReminderNotification(
    Guid ReminderId,
    string IdempotencyKey,
    Guid RecipientUserId,
    Guid AppointmentId,
    Guid BusinessId,
    string BusinessName,
    DateTimeOffset AppointmentStartAtUtc,
    AppointmentReminderType Type,
    bool AllowDevicePresentation = true);
