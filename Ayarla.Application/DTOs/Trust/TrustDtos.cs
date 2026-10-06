using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Trust;

public sealed class TrustReasonDto
{
    [Required, StringLength(1000, MinimumLength = 5)] public string Reason { get; set; } = string.Empty;
}

public sealed class InvitationDecisionDto
{
    public bool Accept { get; set; }
    [StringLength(64, MinimumLength = 64)] public string? Token { get; set; }
}

public sealed record EmployeeInvitationDto(Guid Id, string BusinessName, string Title,
    string Status, DateTime ExpiresAtUtc, Guid RecipientId);

public sealed class CreateReportDto
{
    [Required, RegularExpression("^(User|Review|ChatMessage)$")] public string TargetKind { get; set; } = string.Empty;
    public Guid TargetId { get; set; }
    [Required, StringLength(1000, MinimumLength = 5)] public string Reason { get; set; } = string.Empty;
}

public sealed class ModerationDecisionDto
{
    [Required, RegularExpression("^(Dismiss|Hide|Suspend|Restore|Uphold)$")] public string Action { get; set; } = string.Empty;
    [Required, StringLength(1000, MinimumLength = 5)] public string Reason { get; set; } = string.Empty;
}

public sealed class BusinessDecisionDto
{
    [Required, RegularExpression("^(Verified|Rejected|Suspended)$")] public string Status { get; set; } = string.Empty;
    [Required, StringLength(1000, MinimumLength = 5)] public string Reason { get; set; } = string.Empty;
    [StringLength(1000)] public string? Evidence { get; set; }
}

public sealed record BusinessTrustDto(Guid BusinessId, string Status, string? Reason, string? Appeal);
public sealed record ModerationReportDto(Guid Id, string TargetKind, Guid TargetId, string Reason,
    string Status, string? Decision, string? DecisionReason, string? AppealReason, string? AppealDecisionReason,
    DateTime CreatedAtUtc, bool CanAppeal, string? Evidence);
public sealed record UserBlockDto(Guid UserId, string Reason, DateTime CreatedAtUtc);
