using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public sealed class SecurityAuditEvent : ITenantOwned
{
    public const int TargetEntityTypeMaxLength = 100;
    public const int ReasonCodeMaxLength = 100;
    public const int SummaryMaxLength = 500;

    private SecurityAuditEvent()
    {
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public SecurityAuditEventType EventType { get; private set; }
    public Guid ActorUserId { get; private set; }
    public AppUser ActorUser { get; private set; } = null!;
    public string TargetEntityType { get; private set; } = string.Empty;
    public Guid TargetEntityId { get; private set; }
    public string ReasonCode { get; private set; } = string.Empty;
    public string Summary { get; private set; } = string.Empty;
    public DateTime OccurredAtUtc { get; private set; }

    public static SecurityAuditEvent Create(
        Guid tenantId,
        SecurityAuditEventType eventType,
        Guid actorUserId,
        string targetEntityType,
        Guid targetEntityId,
        string reasonCode,
        string summary,
        DateTime occurredAtUtc)
    {
        if (tenantId == Guid.Empty || actorUserId == Guid.Empty || targetEntityId == Guid.Empty)
        {
            throw new ArgumentException("Audit tenant, actor, and target identifiers are required.");
        }

        if (!Enum.IsDefined(eventType))
        {
            throw new ArgumentOutOfRangeException(nameof(eventType));
        }

        if (occurredAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Audit event timestamp must use UTC.", nameof(occurredAtUtc));
        }

        return new SecurityAuditEvent
        {
            TenantId = tenantId,
            EventType = eventType,
            ActorUserId = actorUserId,
            TargetEntityType = NormalizeToken(
                targetEntityType,
                TargetEntityTypeMaxLength,
                nameof(targetEntityType)),
            TargetEntityId = targetEntityId,
            ReasonCode = NormalizeToken(reasonCode, ReasonCodeMaxLength, nameof(reasonCode)),
            Summary = NormalizeText(summary, SummaryMaxLength, nameof(summary)),
            OccurredAtUtc = occurredAtUtc
        };
    }

    private static string NormalizeToken(string value, int maxLength, string parameterName)
    {
        var normalized = NormalizeText(value, maxLength, parameterName);
        if (normalized.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '_' and not '-' and not '.'))
        {
            throw new ArgumentException(
                "Audit classification values may contain only ASCII letters, numbers, dots, dashes, and underscores.",
                parameterName);
        }

        return normalized;
    }

    private static string NormalizeText(string value, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Audit classification text is required.", parameterName);
        }

        var normalized = value.Trim();
        if (normalized.Length > maxLength)
        {
            throw new ArgumentException(
                $"Audit classification text cannot exceed {maxLength} characters.",
                parameterName);
        }

        return normalized;
    }
}
