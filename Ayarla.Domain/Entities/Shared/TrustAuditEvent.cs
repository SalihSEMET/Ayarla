using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

// Global trust operations may have no tenant. Kept separate from operational tenant audit.
public sealed class TrustAuditEvent : BaseEntity
{
    public Guid ActorUserId { get; set; }
    public Guid? TenantId { get; set; }
    public Guid TargetId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}
