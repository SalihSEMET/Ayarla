using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.Queue;

public sealed class QueueAvailabilityDto
{
    public Guid BusinessId { get; set; }
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
    public Guid EmployeeServiceId { get; set; }
    public bool IsEnabled { get; set; }
    public bool CanJoin { get; set; }
    public string? UnavailableReason { get; set; }
    public DateTimeOffset? WindowStartsAtUtc { get; set; }
    public DateTimeOffset? WindowEndsAtUtc { get; set; }
    public DateOnly LocalDate { get; set; }
    public QueuePeriod? Period { get; set; }
    public int Capacity { get; set; }
    public int AdmittedCount { get; set; }
    public int RemainingCapacity { get; set; }
    public int EstimatedWaitMinutes { get; set; }
}
