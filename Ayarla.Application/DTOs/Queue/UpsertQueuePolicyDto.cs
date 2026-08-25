using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.Queue;

public sealed class UpsertQueuePolicyDto
{
    public Guid EmployeeServiceId { get; set; }
    public QueueCapacityMode CapacityMode { get; set; }
    public int? DailyQuota { get; set; }
    public int? MorningQuota { get; set; }
    public int? AfternoonQuota { get; set; }
    public TimeOnly? AfternoonStartsAt { get; set; }
}
