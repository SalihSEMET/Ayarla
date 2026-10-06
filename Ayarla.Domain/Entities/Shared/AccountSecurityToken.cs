using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

public sealed class AccountSecurityToken : BaseEntity
{
    public Guid UserId { get; set; }
    public string Purpose { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public long SecurityRevision { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
