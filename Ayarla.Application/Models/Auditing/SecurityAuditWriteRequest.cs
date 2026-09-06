using Ayarla.Domain.Enums;

namespace Ayarla.Application.Models.Auditing;

public sealed record SecurityAuditWriteRequest(
    Guid TenantId,
    SecurityAuditEventType EventType,
    Guid ActorUserId,
    string TargetEntityType,
    Guid TargetEntityId,
    string ReasonCode,
    string Summary,
    DateTime OccurredAtUtc);
