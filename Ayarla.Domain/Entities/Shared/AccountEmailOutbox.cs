using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

public sealed class AccountEmailOutbox : BaseEntity
{
    public string ProtectedPayload { get; set; } = string.Empty;
    public string Template { get; set; } = string.Empty;
    public int AttemptCount { get; set; }
    public DateTime NextAttemptAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? LeaseExpiresAtUtc { get; set; }
    public DateTime? DeliveredAtUtc { get; set; }
    public bool PermanentlyFailed { get; set; }
    public string? LastErrorCode { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
