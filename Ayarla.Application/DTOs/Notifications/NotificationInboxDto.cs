namespace Ayarla.Application.DTOs.Notifications;

public sealed record NotificationInboxDto(
    Guid Id, string IdempotencyKey, string Category, string Type, string Title,
    string Body, string TargetUrl, Guid? ActorUserId, DateTime OccurredAtUtc,
    DateTime? ReadAtUtc, Guid RecipientUserId, bool AllowDevicePresentation = true,
    string TimeZoneId = "Europe/Istanbul");

public sealed record NotificationInboxPage(
    IReadOnlyList<NotificationInboxDto> Items, string? NextCursor, int UnreadCount);

public sealed record NotificationPreferenceDto(string Category, bool PushEnabled);
