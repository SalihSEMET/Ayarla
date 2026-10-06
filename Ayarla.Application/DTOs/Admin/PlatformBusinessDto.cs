namespace Ayarla.Application.DTOs.Admin;

public sealed class PlatformBusinessDto
{
    public string VerificationStatus { get; set; } = string.Empty;
    public string? VerificationReason { get; set; }
    public string? VerificationEvidence { get; set; }
    public string? VerificationAppeal { get; set; }
    public bool HasLocationProof { get; set; }
    public bool OwnerEmailVerified { get; set; }
    public string Address { get; set; } = string.Empty;
    public Guid BusinessId { get; set; }
    public Guid TenantId { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string OwnerEmail { get; set; } = string.Empty;
    public int EmployeeCount { get; set; }
    public int AppointmentCount { get; set; }
    public decimal CompletedRevenue { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
