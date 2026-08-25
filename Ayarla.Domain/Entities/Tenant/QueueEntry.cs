using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public class QueueEntry : BaseEntity, ITenantOwned
{
    private QueueEntry()
    {
    }

    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid EmployeeQueuePolicyId { get; private set; }
    public EmployeeQueuePolicy EmployeeQueuePolicy { get; private set; } = null!;
    public Guid EmployeeId { get; private set; }
    public Employee Employee { get; private set; } = null!;
    public Guid EmployeeServiceId { get; private set; }
    public EmployeeService EmployeeService { get; private set; } = null!;
    public Guid CustomerId { get; private set; }
    public AppUser Customer { get; private set; } = null!;
    public DateOnly QueueDate { get; private set; }
    public QueuePeriod Period { get; private set; }
    public int QueueNumber { get; private set; }
    public QueueEntryStatus Status { get; private set; }
    public DateTime JoinedAtUtc { get; private set; }
    public DateTime? CalledAtUtc { get; private set; }
    public DateTime? ServiceStartedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public DateTime? CancelledAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static QueueEntry Create(
        Guid tenantId,
        Guid policyId,
        Guid employeeId,
        Guid employeeServiceId,
        Guid customerId,
        DateOnly queueDate,
        QueuePeriod period,
        int queueNumber,
        DateTime joinedAtUtc)
    {
        if (tenantId == Guid.Empty || policyId == Guid.Empty || employeeId == Guid.Empty ||
            employeeServiceId == Guid.Empty || customerId == Guid.Empty)
        {
            throw new ArgumentException("Queue entry identifiers are required.");
        }

        if (queueNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(queueNumber));
        }

        return new QueueEntry
        {
            TenantId = tenantId,
            EmployeeQueuePolicyId = policyId,
            EmployeeId = employeeId,
            EmployeeServiceId = employeeServiceId,
            CustomerId = customerId,
            QueueDate = queueDate,
            Period = period,
            QueueNumber = queueNumber,
            Status = QueueEntryStatus.Waiting,
            JoinedAtUtc = EnsureUtc(joinedAtUtc)
        };
    }

    public void Cancel(DateTime cancelledAtUtc)
    {
        if (Status != QueueEntryStatus.Waiting)
        {
            throw new InvalidOperationException("Only a waiting queue entry can be cancelled.");
        }

        Status = QueueEntryStatus.Cancelled;
        CancelledAtUtc = EnsureUtc(cancelledAtUtc);
        UpdatedAt = CancelledAtUtc;
    }

    public void Call(DateTime calledAtUtc)
    {
        if (Status != QueueEntryStatus.Waiting)
        {
            throw new InvalidOperationException("Only a waiting queue entry can be called.");
        }

        Status = QueueEntryStatus.Called;
        CalledAtUtc = EnsureUtc(calledAtUtc);
        UpdatedAt = CalledAtUtc;
    }

    public void StartService(DateTime startedAtUtc)
    {
        if (Status != QueueEntryStatus.Called)
        {
            throw new InvalidOperationException("Only a called queue entry can start service.");
        }

        Status = QueueEntryStatus.Serving;
        ServiceStartedAtUtc = EnsureUtc(startedAtUtc);
        UpdatedAt = ServiceStartedAtUtc;
    }

    public void Complete(DateTime completedAtUtc)
    {
        if (Status != QueueEntryStatus.Serving)
        {
            throw new InvalidOperationException("Only a queue entry in service can be completed.");
        }

        Status = QueueEntryStatus.Completed;
        CompletedAtUtc = EnsureUtc(completedAtUtc);
        UpdatedAt = CompletedAtUtc;
    }

    private static DateTime EnsureUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
