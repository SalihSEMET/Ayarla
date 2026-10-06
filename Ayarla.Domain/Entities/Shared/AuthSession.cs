using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

public class AuthSession : BaseEntity
{
    private AuthSession()
    {
    }

    public Guid UserId { get; private set; }
    public AppUser User { get; private set; } = null!;
    public Guid? TenantId { get; private set; }
    public Tenant? Tenant { get; private set; }
    public Guid FamilyId { get; private set; }
    public string RefreshTokenHash { get; private set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string? ReplacedByTokenHash { get; private set; }
    public Guid? RefreshAttemptId { get; private set; }
    public string? RevocationReason { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public long SecurityRevision { get; private set; }
    public bool MfaVerified { get; private set; }

    public bool IsUsable(DateTime utcNow) => RevokedAtUtc is null && ExpiresAtUtc > utcNow;

    public static AuthSession Create(
        Guid userId,
        Guid? tenantId,
        string refreshTokenHash,
        DateTime expiresAtUtc,
        Guid? familyId = null,
        long securityRevision = 0,
        bool mfaVerified = false)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User ID is required.", nameof(userId));
        }

        if (string.IsNullOrWhiteSpace(refreshTokenHash))
        {
            throw new ArgumentException("Refresh token hash is required.", nameof(refreshTokenHash));
        }

        return new AuthSession
        {
            UserId = userId,
            TenantId = tenantId,
            FamilyId = familyId ?? Guid.CreateVersion7(),
            SecurityRevision = securityRevision,
            MfaVerified = mfaVerified,
            RefreshTokenHash = refreshTokenHash,
            ExpiresAtUtc = expiresAtUtc
        };
    }

    public void Rotate(
        DateTime revokedAtUtc,
        string replacementTokenHash,
        Guid refreshAttemptId)
    {
        if (string.IsNullOrWhiteSpace(replacementTokenHash))
        {
            throw new ArgumentException("Replacement token hash is required.", nameof(replacementTokenHash));
        }

        if (refreshAttemptId == Guid.Empty)
        {
            throw new ArgumentException("Refresh attempt ID is required.", nameof(refreshAttemptId));
        }

        Revoke(revokedAtUtc, "Rotated");
        ReplacedByTokenHash = replacementTokenHash;
        RefreshAttemptId = refreshAttemptId;
    }

    public void Revoke(DateTime revokedAtUtc, string reason)
    {
        if (RevokedAtUtc is not null)
        {
            return;
        }

        RevokedAtUtc = revokedAtUtc;
        RevocationReason = reason;
        UpdatedAt = revokedAtUtc;
    }
}
