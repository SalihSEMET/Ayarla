using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

public sealed class AccountSecurityToken : BaseEntity
{
    public static AccountSecurityToken CreatePasswordResetChallenge(Guid challengeId)
    {
        if (challengeId == Guid.Empty) throw new ArgumentException("A challenge ID is required.", nameof(challengeId));
        return new() { Id = challengeId, Purpose = "password-reset-code" };
    }

    public Guid UserId { get; set; }
    public string Purpose { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public string? ProtectedChallengeKey { get; set; }
    public int FailedAttemptCount { get; set; }
    public long SecurityRevision { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
