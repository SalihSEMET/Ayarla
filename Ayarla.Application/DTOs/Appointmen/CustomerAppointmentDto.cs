using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.Appointment;

public sealed class CustomerAppointmentDto
{
    public Guid AppointmentId { get; set; }
    public Guid BusinessId { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public Guid EmployeeServiceId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public DateTimeOffset StartAtUtc { get; set; }
    public DateTimeOffset EndAtUtc { get; set; }
    public AppointmentStatus Status { get; set; }
    public AppointmentStatusReason StatusReason { get; set; }
    public string? StatusReasonNote { get; set; }
    public DateTimeOffset StatusChangedAtUtc { get; set; }
    public DateTimeOffset ApprovalDeadlineAtUtc { get; set; }
    public DateTimeOffset CancelUntilUtc { get; set; }
    public IReadOnlyList<AppointmentLifecycleAction> AllowedActions { get; set; } = [];
    public decimal TotalPrice { get; set; }
    public string? CustomerNote { get; set; }
    public bool CanCancel { get; set; }
    public bool CanReview { get; set; }
    public bool CanReschedule { get; set; }
    public string Version { get; set; } = string.Empty;
}
