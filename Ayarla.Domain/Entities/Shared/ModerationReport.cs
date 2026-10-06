using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

public sealed class ModerationReport : BaseEntity
{
    public Guid ReporterId { get; set; }
    public Guid? TenantId { get; set; }
    public string TargetKind { get; set; } = string.Empty;
    public Guid TargetId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";
    public string? Decision { get; set; }
    public string? DecisionReason { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public string? AppealReason { get; set; }
    public Guid? AppellantId { get; set; }
    public string? AppealDecisionReason { get; set; }
    public string? AppealDecision { get; set; }
    public bool EnforcementActive { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
