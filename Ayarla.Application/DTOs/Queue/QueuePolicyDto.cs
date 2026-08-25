using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.Queue;

public sealed class QueuePolicyDto
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid EmployeeServiceId { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;
    public QueueCapacityMode CapacityMode { get; set; }
    public int? DailyQuota { get; set; }
    public int? MorningQuota { get; set; }
    public int? AfternoonQuota { get; set; }
    public TimeOnly? AfternoonStartsAt { get; set; }
}
