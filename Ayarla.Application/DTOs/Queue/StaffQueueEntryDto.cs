using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.Queue;

public sealed class StaffQueueEntryDto
{
    public Guid Id { get; set; }
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public Guid EmployeeServiceId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public DateOnly QueueDate { get; set; }
    public QueuePeriod Period { get; set; }
    public int QueueNumber { get; set; }
    public QueueEntryStatus Status { get; set; }
    public DateTimeOffset JoinedAtUtc { get; set; }
    public DateTimeOffset WaitingSinceUtc { get; set; }
    public DateTimeOffset? WindowEndsAtUtc { get; set; }
    public DateTimeOffset? CalledAtUtc { get; set; }
    public DateTimeOffset? CalledExpiresAtUtc { get; set; }
    public DateTimeOffset? ServiceStartedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public DateTimeOffset? ExpiredAtUtc { get; set; }
    public DateTimeOffset? NoShowAtUtc { get; set; }
    public bool CanStart { get; set; }
    public bool CanComplete { get; set; }
    public bool CanRecall { get; set; }
    public bool CanMarkNoShow { get; set; }
    public bool CanReturnToQueue { get; set; }
}
