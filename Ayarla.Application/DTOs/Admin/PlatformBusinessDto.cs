namespace Ayarla.Application.DTOs.Admin;

public sealed class PlatformBusinessDto
{
    public Guid BusinessId { get; set; }
    public Guid TenantId { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string OwnerEmail { get; set; } = string.Empty;
    public int SubscriptionPlan { get; set; }
    public int EmployeeCount { get; set; }
    public int AppointmentCount { get; set; }
    public decimal CompletedRevenue { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
