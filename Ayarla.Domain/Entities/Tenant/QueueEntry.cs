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
    public DateTime WaitingSinceUtc { get; private set; }
    public DateTime? WindowEndsAtUtc { get; private set; }
    public DateTime? CalledAtUtc { get; private set; }
    public DateTime? CalledExpiresAtUtc { get; private set; }
    public DateTime? ServiceStartedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public DateTime? CancelledAtUtc { get; private set; }
    public DateTime? ExpiredAtUtc { get; private set; }
    public DateTime? NoShowAtUtc { get; private set; }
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
        DateTime joinedAtUtc,
        DateTime? windowEndsAtUtc = null,
        DateTime? waitingSinceUtc = null)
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

        if (!Enum.IsDefined(period))
        {
            throw new ArgumentOutOfRangeException(nameof(period));
        }

        EnsureUtc(joinedAtUtc, nameof(joinedAtUtc));
        if (windowEndsAtUtc.HasValue)
        {
            ValidateWindowEnd(windowEndsAtUtc.Value, joinedAtUtc);
        }
        var positionTime = waitingSinceUtc ?? joinedAtUtc;
        EnsureUtc(positionTime, nameof(waitingSinceUtc));
        if (positionTime < joinedAtUtc)
        {
            throw new ArgumentException("Queue position timestamp cannot precede joining.", nameof(waitingSinceUtc));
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
            JoinedAtUtc = joinedAtUtc,
            WaitingSinceUtc = positionTime,
            WindowEndsAtUtc = windowEndsAtUtc,
            CreatedAt = joinedAtUtc
        };
    }

    public void InitializeWindow(DateTime windowEndsAtUtc)
    {
        if (WindowEndsAtUtc.HasValue)
        {
            throw new InvalidOperationException("A queue entry window cannot be changed after initialization.");
        }

        ValidateWindowEnd(windowEndsAtUtc, JoinedAtUtc);
        WindowEndsAtUtc = windowEndsAtUtc;
        if (CalledExpiresAtUtc > windowEndsAtUtc)
        {
            CalledExpiresAtUtc = windowEndsAtUtc;
        }
    }

    public void Cancel(DateTime cancelledAtUtc)
    {
        if (Status != QueueEntryStatus.Waiting)
        {
            throw new InvalidOperationException("Only a waiting queue entry can be cancelled.");
        }

        EnsureChronologicalTimestamp(cancelledAtUtc, nameof(cancelledAtUtc));
        Status = QueueEntryStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        UpdatedAt = CancelledAtUtc;
    }

    public void Call(DateTime calledAtUtc, int timeoutMinutes = 5)
    {
        if (Status != QueueEntryStatus.Waiting)
        {
            throw new InvalidOperationException("Only a waiting queue entry can be called.");
        }

        var deadline = GetCallDeadline(calledAtUtc, timeoutMinutes);
        Status = QueueEntryStatus.Called;
        CalledAtUtc = calledAtUtc;
        CalledExpiresAtUtc = deadline;
        UpdatedAt = calledAtUtc;
    }

    public void Recall(DateTime calledAtUtc, int timeoutMinutes = 5)
    {
        if (Status != QueueEntryStatus.Called)
        {
            throw new InvalidOperationException("Only a called queue entry can be recalled.");
        }

        var deadline = GetCallDeadline(calledAtUtc, timeoutMinutes);
        CalledAtUtc = calledAtUtc;
        CalledExpiresAtUtc = deadline;
        UpdatedAt = calledAtUtc;
    }

    public void MarkNoShow(DateTime changedAtUtc)
    {
        if (Status != QueueEntryStatus.Called)
        {
            throw new InvalidOperationException("Only a called queue entry can be marked as no-show.");
        }

        EnsureChronologicalTimestamp(changedAtUtc, nameof(changedAtUtc));
        Status = QueueEntryStatus.NoShow;
        NoShowAtUtc = changedAtUtc;
        UpdatedAt = changedAtUtc;
    }

    public void ReturnToQueue(DateTime returnedAtUtc, DateTime? waitingSinceUtc = null)
    {
        if (Status != QueueEntryStatus.Called)
        {
            throw new InvalidOperationException("Only a called queue entry can return to the queue.");
        }

        EnsureChronologicalTimestamp(returnedAtUtc, nameof(returnedAtUtc));
        EnsureOpenWindow(returnedAtUtc);
        var positionTime = waitingSinceUtc ?? returnedAtUtc;
        EnsureUtc(positionTime, nameof(waitingSinceUtc));
        if (positionTime < returnedAtUtc)
        {
            throw new ArgumentException("Queue position timestamp cannot precede returning.", nameof(waitingSinceUtc));
        }
        Status = QueueEntryStatus.Waiting;
        WaitingSinceUtc = positionTime;
        CalledAtUtc = null;
        CalledExpiresAtUtc = null;
        UpdatedAt = returnedAtUtc;
    }

    public void Expire(DateTime expiredAtUtc, bool windowClosed = false)
    {
        if (Status is not (QueueEntryStatus.Waiting or QueueEntryStatus.Called))
        {
            throw new InvalidOperationException("Only a waiting or called queue entry can expire.");
        }

        EnsureChronologicalTimestamp(expiredAtUtc, nameof(expiredAtUtc));
        if (!windowClosed && WindowEndsAtUtc.HasValue && expiredAtUtc < WindowEndsAtUtc.Value)
        {
            throw new InvalidOperationException("A queue entry cannot expire before its window ends.");
        }

        Status = QueueEntryStatus.Expired;
        ExpiredAtUtc = expiredAtUtc;
        UpdatedAt = expiredAtUtc;
    }

    public void StartService(DateTime startedAtUtc)
    {
        if (Status != QueueEntryStatus.Called)
        {
            throw new InvalidOperationException("Only a called queue entry can start service.");
        }

        EnsureChronologicalTimestamp(startedAtUtc, nameof(startedAtUtc));
        EnsureOpenWindow(startedAtUtc);
        if (CalledExpiresAtUtc.HasValue && startedAtUtc >= CalledExpiresAtUtc.Value)
        {
            throw new InvalidOperationException("A queue entry cannot start service after its call deadline.");
        }

        Status = QueueEntryStatus.Serving;
        ServiceStartedAtUtc = startedAtUtc;
        UpdatedAt = ServiceStartedAtUtc;
    }

    public void Complete(DateTime completedAtUtc)
    {
        if (Status != QueueEntryStatus.Serving)
        {
            throw new InvalidOperationException("Only a queue entry in service can be completed.");
        }

        EnsureChronologicalTimestamp(completedAtUtc, nameof(completedAtUtc));
        Status = QueueEntryStatus.Completed;
        CompletedAtUtc = completedAtUtc;
        UpdatedAt = CompletedAtUtc;
    }

    private DateTime GetCallDeadline(DateTime calledAtUtc, int timeoutMinutes)
    {
        if (timeoutMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timeoutMinutes), "Call timeout must be positive.");
        }

        EnsureChronologicalTimestamp(calledAtUtc, nameof(calledAtUtc));
        EnsureOpenWindow(calledAtUtc);
        var deadline = calledAtUtc.AddMinutes(timeoutMinutes);
        return WindowEndsAtUtc.HasValue && deadline > WindowEndsAtUtc.Value
            ? WindowEndsAtUtc.Value
            : deadline;
    }

    private void EnsureOpenWindow(DateTime timestampUtc)
    {
        if (WindowEndsAtUtc.HasValue && timestampUtc >= WindowEndsAtUtc.Value)
        {
            throw new InvalidOperationException("The queue entry window has ended.");
        }
    }

    private void EnsureChronologicalTimestamp(DateTime timestampUtc, string parameterName)
    {
        EnsureUtc(timestampUtc, parameterName);
        if (timestampUtc < (UpdatedAt ?? JoinedAtUtc))
        {
            throw new InvalidOperationException("Queue entry changes must be recorded chronologically.");
        }
    }

    private static void ValidateWindowEnd(DateTime windowEndsAtUtc, DateTime joinedAtUtc)
    {
        EnsureUtc(windowEndsAtUtc, nameof(windowEndsAtUtc));
        if (windowEndsAtUtc <= joinedAtUtc)
        {
            throw new ArgumentException("Queue entry window must end after joining.", nameof(windowEndsAtUtc));
        }
    }

    private static void EnsureUtc(DateTime value, string parameterName)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Queue entry timestamps must use UTC.", parameterName);
        }
    }
}
