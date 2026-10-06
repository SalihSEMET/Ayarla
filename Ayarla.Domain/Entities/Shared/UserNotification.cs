using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

/// <summary>A user-owned inbox entry. Producer identifiers are server generated.</summary>
public sealed class UserNotification : BaseEntity
{
    public Guid RecipientUserId { get; set; }
    public Guid? TenantId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string Category { get; set; } = "appointments";
    public string Type { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string TargetUrl { get; set; } = "/notifications";
    public string IdempotencyKey { get; set; } = string.Empty;
    public string DataJson { get; set; } = "{}";
    public Guid? ConversationId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public DateTime? ReadAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class NotificationPreference : BaseEntity
{
    public Guid UserId { get; set; }
    public string Category { get; set; } = string.Empty;
    public bool PushEnabled { get; set; } = true;
}

public enum NotificationChannel { Realtime = 1, Expo = 2 }
public enum NotificationDeliveryStatus
{
    Pending = 1, Processing = 2, Retry = 3, Succeeded = 4, Failed = 5, Skipped = 6
}

/// <summary>One independently leased delivery channel, committed with its inbox entry.</summary>
public sealed class NotificationOutbox : BaseEntity
{
    public Guid NotificationId { get; set; }
    public UserNotification Notification { get; set; } = null!;
    public NotificationChannel Channel { get; set; }
    public NotificationDeliveryStatus Status { get; set; } = NotificationDeliveryStatus.Pending;
    public int AttemptCount { get; set; }
    public DateTime NextAttemptAtUtc { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTime? LeaseUntilUtc { get; set; }
    public string? LastErrorCode { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public enum PushReceiptStatus
{
    NeedsSend = 1, Accepted = 2, ProviderAccepted = 3, Failed = 4, Unknown = 5
}

/// <summary>Expo acceptance and APNs/FCM acceptance are not physical device delivery.</summary>
public sealed class NotificationPushReceipt : BaseEntity
{
    public Guid OutboxId { get; set; }
    public NotificationOutbox Outbox { get; set; } = null!;
    public Guid DevicePushTokenId { get; set; }
    public string TokenFingerprint { get; set; } = string.Empty;
    public string? TicketId { get; set; }
    public PushReceiptStatus Status { get; set; } = PushReceiptStatus.NeedsSend;
    public DateTime? AcceptedAtUtc { get; set; }
    public DateTime NextCheckAtUtc { get; set; }
    public int CheckCount { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTime? LeaseUntilUtc { get; set; }
    public string? LastErrorCode { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
