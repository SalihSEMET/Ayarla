using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public class EmployeeQueuePolicy : BaseEntity, ITenantOwned
{
    private EmployeeQueuePolicy()
    {
    }

    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid EmployeeId { get; private set; }
    public Employee Employee { get; private set; } = null!;
    public Guid EmployeeServiceId { get; private set; }
    public EmployeeService EmployeeService { get; private set; } = null!;
    public QueueCapacityMode CapacityMode { get; private set; }
    public int? DailyQuota { get; private set; }
    public int? MorningQuota { get; private set; }
    public int? AfternoonQuota { get; private set; }
    public TimeOnly? AfternoonStartsAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public ICollection<QueueEntry> Entries { get; private set; } = new List<QueueEntry>();

    public static EmployeeQueuePolicy CreateDaily(
        Guid tenantId,
        Guid employeeId,
        Guid employeeServiceId,
        int quota)
    {
        ValidateIdentity(tenantId, employeeId, employeeServiceId);
        ValidateQuota(quota, nameof(quota));

        return new EmployeeQueuePolicy
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            EmployeeServiceId = employeeServiceId,
            CapacityMode = QueueCapacityMode.Daily,
            DailyQuota = quota
        };
    }

    public void ConfigureDaily(int quota)
    {
        ValidateQuota(quota, nameof(quota));
        CapacityMode = QueueCapacityMode.Daily;
        DailyQuota = quota;
        MorningQuota = null;
        AfternoonQuota = null;
        AfternoonStartsAt = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void ConfigureSplitDay(
        int morningQuota,
        int afternoonQuota,
        TimeOnly afternoonStartsAt)
    {
        ValidateQuota(morningQuota, nameof(morningQuota));
        ValidateQuota(afternoonQuota, nameof(afternoonQuota));
        if (afternoonStartsAt < new TimeOnly(10, 0) ||
            afternoonStartsAt > new TimeOnly(18, 0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(afternoonStartsAt),
                "Afternoon start time must be between 10:00 and 18:00.");
        }

        CapacityMode = QueueCapacityMode.SplitDay;
        DailyQuota = null;
        MorningQuota = morningQuota;
        AfternoonQuota = afternoonQuota;
        AfternoonStartsAt = afternoonStartsAt;
        UpdatedAt = DateTime.UtcNow;
    }

    public QueuePeriod ResolvePeriod(TimeOnly localTime) => CapacityMode switch
    {
        QueueCapacityMode.Daily => QueuePeriod.Daily,
        QueueCapacityMode.SplitDay when localTime < AfternoonStartsAt!.Value => QueuePeriod.Morning,
        QueueCapacityMode.SplitDay => QueuePeriod.Afternoon,
        _ => throw new InvalidOperationException("Unsupported queue capacity mode.")
    };

    public int GetQuota(QueuePeriod period) => period switch
    {
        QueuePeriod.Daily when CapacityMode == QueueCapacityMode.Daily => DailyQuota!.Value,
        QueuePeriod.Morning when CapacityMode == QueueCapacityMode.SplitDay => MorningQuota!.Value,
        QueuePeriod.Afternoon when CapacityMode == QueueCapacityMode.SplitDay => AfternoonQuota!.Value,
        _ => throw new InvalidOperationException("Queue period does not match the capacity mode.")
    };

    private static void ValidateIdentity(Guid tenantId, Guid employeeId, Guid employeeServiceId)
    {
        if (tenantId == Guid.Empty || employeeId == Guid.Empty || employeeServiceId == Guid.Empty)
        {
            throw new ArgumentException("Tenant, employee and service identifiers are required.");
        }
    }

    private static void ValidateQuota(int quota, string parameterName)
    {
        if (quota is < 1 or > 1000)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                "Queue quota must be between 1 and 1000.");
        }
    }
}
