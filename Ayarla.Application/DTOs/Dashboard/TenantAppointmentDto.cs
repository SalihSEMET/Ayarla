using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.Dashboard;

public class TenantAppointmentDto
{
    public Guid Id { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
    public string EmployeeName { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;
    public DateTime StartAtUtc { get; set; }
    public DateTime EndAtUtc { get; set; }
    public AppointmentStatus Status { get; set; }
    public AppointmentStatusReason StatusReason { get; set; }
    public string? StatusReasonNote { get; set; }
    public DateTime StatusChangedAtUtc { get; set; }
    public DateTime ApprovalDeadlineAtUtc { get; set; }
    public DateTime CancelUntilUtc { get; set; }
    public IReadOnlyList<AppointmentLifecycleAction> AllowedActions { get; set; } = [];
    public decimal? TotalPrice { get; set; }
    public string? CustomerNote { get; set; }
}
