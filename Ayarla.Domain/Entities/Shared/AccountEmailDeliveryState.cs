using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

public sealed class AccountEmailDeliveryState : BaseEntity
{
    public static readonly Guid SingletonId = new("98958a49-327a-4851-94cb-1a9b45ca0f3e");
    public DateTime? PausedUntilUtc { get; set; }
    public string? LastErrorCode { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

// Contains no recipient, content or sender credential. Counts attempts, not only successes.
public sealed class AccountEmailDeliveryAttempt : BaseEntity;
