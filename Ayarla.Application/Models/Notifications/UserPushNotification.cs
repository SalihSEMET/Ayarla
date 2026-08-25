namespace Ayarla.Application.Models.Notifications;

public sealed record UserPushNotification(
    Guid RecipientUserId,
    string Title,
    string Body,
    IReadOnlyDictionary<string, string> Data,
    string IdempotencyKey);
