using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public class Appointment : BaseEntity, ITenantOwned
{
    private Appointment()
    {
    }

    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid CustomerId { get; private set; }
    public AppUser Customer { get; private set; } = null!;
    public Guid? BookingRequestId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Employee Employee { get; private set; } = null!;
    public Guid EmployeeServiceId { get; private set; }
    public EmployeeService EmployeeService { get; private set; } = null!;
    public DateTime StartAtUtc { get; private set; }
    public DateTime EndAtUtc { get; private set; }
    public DateTime ReservedUntilUtc { get; private set; }
    public DateTime ApprovalDeadlineAtUtc { get; private set; }
    public AppointmentStatus Status { get; private set; } = AppointmentStatus.Pending;
    public DateTime StatusChangedAtUtc { get; private set; }
    public AppointmentStatusReason StatusReason { get; private set; } =
        AppointmentStatusReason.Created;
    public string? StatusReasonNote { get; private set; }
    public decimal TotalPrice { get; private set; }
    public string? CustomerNote { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public Guid? LastRescheduleRequestId { get; private set; }

    public AppointmentStatusHistory? Reschedule(DateTime start, DateTime end, DateTime reservedUntil, DateTime deadline,
        Guid requestId, bool byCustomer, DateTime nowUtc, Guid actor, string reason)
    {
        if (!IsActive || Status is not (AppointmentStatus.Pending or AppointmentStatus.Approved) || nowUtc >= StartAtUtc)
            throw new InvalidOperationException("Only future pending or approved appointments can be moved.");
        if (start.Kind != DateTimeKind.Utc || end.Kind != DateTimeKind.Utc || reservedUntil.Kind != DateTimeKind.Utc ||
            deadline.Kind != DateTimeKind.Utc || nowUtc.Kind != DateTimeKind.Utc || start <= nowUtc || end <= start ||
            reservedUntil < end || deadline < nowUtc || deadline > start || requestId == Guid.Empty || actor == Guid.Empty ||
            string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 3 or > 500)
            throw new ArgumentException("Invalid reschedule window.");
        StartAtUtc = start; EndAtUtc = end; ReservedUntilUtc = reservedUntil; ApprovalDeadlineAtUtc = deadline;
        LastRescheduleRequestId = requestId;
        // Customer-selected moves require a fresh business decision; staff moves retain the prior status.
        AppointmentStatusHistory? history = null;
        if (byCustomer && Status == AppointmentStatus.Approved)
        {
            history = AppointmentStatusHistory.Create(TenantId, Id, Status, AppointmentStatus.Pending,
                AppointmentActorType.Customer, actor, AppointmentStatusReason.Rescheduled, reason.Trim(), nowUtc);
            Histories.Add(history);
            Status = AppointmentStatus.Pending; StatusChangedAtUtc = nowUtc;
            StatusReason = AppointmentStatusReason.Rescheduled; StatusReasonNote = reason.Trim();
        }
        UpdatedAt = nowUtc;
        return history;
    }
    public ICollection<Review> Reviews { get; private set; } = new List<Review>();
    public ICollection<AppointmentReminder> Reminders { get; private set; } = new List<AppointmentReminder>();
    public ICollection<AppointmentStatusHistory> Histories { get; private set; } =
        new List<AppointmentStatusHistory>();

    public bool BlocksAvailability =>
        IsActive && Status is
            AppointmentStatus.Pending or
            AppointmentStatus.Approved or
            AppointmentStatus.CheckedIn or
            AppointmentStatus.InProgress;

    public IReadOnlyList<AppointmentLifecycleAction> GetAllowedActions(
        DateTime evaluatedAtUtc,
        TimeSpan noShowGracePeriod)
    {
        if (evaluatedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Evaluation timestamp must use UTC.", nameof(evaluatedAtUtc));
        }

        if (noShowGracePeriod < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(noShowGracePeriod),
                "No-show grace period cannot be negative.");
        }

        return Status switch
        {
            AppointmentStatus.Pending when evaluatedAtUtc < ApprovalDeadlineAtUtc =>
            [
                AppointmentLifecycleAction.Approve,
                AppointmentLifecycleAction.Reject,
                AppointmentLifecycleAction.Cancel
            ],
            AppointmentStatus.Approved when
                evaluatedAtUtc >= EndAtUtc.Add(noShowGracePeriod) =>
                [AppointmentLifecycleAction.MarkNoShow],
            AppointmentStatus.Approved when evaluatedAtUtc >= EndAtUtc =>
                [AppointmentLifecycleAction.Cancel],
            AppointmentStatus.Approved =>
            [
                AppointmentLifecycleAction.CheckIn,
                AppointmentLifecycleAction.Cancel
            ],
            AppointmentStatus.CheckedIn when evaluatedAtUtc >= StartAtUtc =>
            [
                AppointmentLifecycleAction.StartService,
                AppointmentLifecycleAction.Cancel
            ],
            AppointmentStatus.CheckedIn =>
                [AppointmentLifecycleAction.Cancel],
            AppointmentStatus.InProgress when evaluatedAtUtc >= StartAtUtc =>
                [AppointmentLifecycleAction.Complete],
            _ => []
        };
    }

    public static Appointment Create(
        Guid tenantId,
        Guid customerId,
        Guid employeeId,
        Guid employeeServiceId,
        DateTime startAtUtc,
        DateTime endAtUtc,
        DateTime reservedUntilUtc,
        decimal totalPrice,
        string? customerNote,
        DateTime createdAtUtc,
        DateTime approvalDeadlineAtUtc,
        Guid? bookingRequestId = null)
    {
        if (tenantId == Guid.Empty || customerId == Guid.Empty || employeeId == Guid.Empty ||
            employeeServiceId == Guid.Empty)
        {
            throw new ArgumentException("Appointment identifiers are required.");
        }

        if (startAtUtc.Kind != DateTimeKind.Utc || endAtUtc.Kind != DateTimeKind.Utc ||
            reservedUntilUtc.Kind != DateTimeKind.Utc || createdAtUtc.Kind != DateTimeKind.Utc ||
            approvalDeadlineAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Appointment timestamps must use UTC.");
        }

        if (endAtUtc <= startAtUtc)
        {
            throw new ArgumentException("Appointment end must be after its start.", nameof(endAtUtc));
        }

        if (reservedUntilUtc < endAtUtc)
        {
            throw new ArgumentException(
                "Reserved-until time cannot be before the appointment end.",
                nameof(reservedUntilUtc));
        }

        if (approvalDeadlineAtUtc < createdAtUtc || approvalDeadlineAtUtc > startAtUtc)
        {
            throw new ArgumentException(
                "Approval deadline must be between appointment creation and start.",
                nameof(approvalDeadlineAtUtc));
        }

        if (totalPrice < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalPrice), "Price cannot be negative.");
        }

        if (bookingRequestId == Guid.Empty)
        {
            throw new ArgumentException(
                "Booking request ID cannot be empty when supplied.",
                nameof(bookingRequestId));
        }

        var appointment = new Appointment
        {
            TenantId = tenantId,
            CustomerId = customerId,
            BookingRequestId = bookingRequestId,
            EmployeeId = employeeId,
            EmployeeServiceId = employeeServiceId,
            StartAtUtc = startAtUtc,
            EndAtUtc = endAtUtc,
            ReservedUntilUtc = reservedUntilUtc,
            ApprovalDeadlineAtUtc = approvalDeadlineAtUtc,
            StatusChangedAtUtc = createdAtUtc,
            StatusReason = AppointmentStatusReason.Created,
            TotalPrice = totalPrice,
            CustomerNote = string.IsNullOrWhiteSpace(customerNote) ? null : customerNote.Trim(),
            CreatedAt = createdAtUtc
        };

        appointment.Histories.Add(AppointmentStatusHistory.Create(
            tenantId,
            appointment.Id,
            fromStatus: null,
            AppointmentStatus.Pending,
            AppointmentActorType.Customer,
            customerId,
            AppointmentStatusReason.Created,
            reasonNote: null,
            createdAtUtc));
        return appointment;
    }

    public AppointmentStatusHistory TransitionTo(
        AppointmentLifecycleAction action,
        AppointmentActorType actorType,
        Guid? actorUserId,
        AppointmentStatusReason reason,
        string? reasonNote,
        DateTime changedAtUtc)
    {
        if (!Enum.IsDefined(action))
        {
            throw new ArgumentOutOfRangeException(nameof(action));
        }

        if (changedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Status timestamp must use UTC.", nameof(changedAtUtc));
        }

        if (changedAtUtc < StatusChangedAtUtc)
        {
            throw new InvalidOperationException(
                "Appointment status changes must be recorded chronologically.");
        }

        var newStatus = (Status, action) switch
        {
            (AppointmentStatus.Pending, AppointmentLifecycleAction.Approve) =>
                AppointmentStatus.Approved,
            (AppointmentStatus.Pending, AppointmentLifecycleAction.Reject or
                AppointmentLifecycleAction.Cancel) => AppointmentStatus.Canceled,
            (AppointmentStatus.Approved, AppointmentLifecycleAction.CheckIn) =>
                AppointmentStatus.CheckedIn,
            (AppointmentStatus.Approved, AppointmentLifecycleAction.Cancel) =>
                AppointmentStatus.Canceled,
            (AppointmentStatus.Approved, AppointmentLifecycleAction.MarkNoShow) =>
                AppointmentStatus.NoShow,
            (AppointmentStatus.CheckedIn, AppointmentLifecycleAction.StartService) =>
                AppointmentStatus.InProgress,
            (AppointmentStatus.CheckedIn, AppointmentLifecycleAction.Cancel) =>
                AppointmentStatus.Canceled,
            (AppointmentStatus.InProgress, AppointmentLifecycleAction.Complete) =>
                AppointmentStatus.Completed,
            _ => throw new InvalidOperationException(
                $"Appointment cannot apply action {action} while in status {Status}.")
        };

        EnsureActionReason(action, reason);
        if (newStatus == AppointmentStatus.CheckedIn && changedAtUtc >= EndAtUtc)
        {
            throw new InvalidOperationException(
                "An appointment cannot be checked in after its scheduled end.");
        }

        if (newStatus == AppointmentStatus.InProgress && changedAtUtc < StartAtUtc)
        {
            throw new InvalidOperationException(
                "Appointment service cannot start before its scheduled start.");
        }

        if (newStatus == AppointmentStatus.Completed && changedAtUtc < StartAtUtc)
        {
            throw new InvalidOperationException(
                "An appointment cannot be completed before it starts.");
        }

        if (newStatus == AppointmentStatus.NoShow && changedAtUtc < EndAtUtc)
        {
            throw new InvalidOperationException(
                "An appointment cannot be marked as no-show before it ends.");
        }

        var history = AppointmentStatusHistory.Create(
            TenantId,
            Id,
            Status,
            newStatus,
            actorType,
            actorUserId,
            reason,
            reasonNote,
            changedAtUtc);
        Status = newStatus;
        StatusChangedAtUtc = changedAtUtc;
        StatusReason = reason;
        StatusReasonNote = history.ReasonNote;
        UpdatedAt = changedAtUtc;
        Histories.Add(history);
        return history;
    }

    private static void EnsureActionReason(
        AppointmentLifecycleAction action,
        AppointmentStatusReason reason)
    {
        var isValid = action switch
        {
            AppointmentLifecycleAction.Approve => reason == AppointmentStatusReason.Approved,
            AppointmentLifecycleAction.Reject =>
                reason == AppointmentStatusReason.RejectedByBusiness,
            AppointmentLifecycleAction.CheckIn => reason == AppointmentStatusReason.CheckedIn,
            AppointmentLifecycleAction.StartService =>
                reason == AppointmentStatusReason.ServiceStarted,
            AppointmentLifecycleAction.Complete =>
                reason == AppointmentStatusReason.ServiceCompleted,
            AppointmentLifecycleAction.Cancel => reason is
                AppointmentStatusReason.CanceledByCustomer or
                AppointmentStatusReason.CanceledByBusiness or
                AppointmentStatusReason.ApprovalExpired,
            AppointmentLifecycleAction.MarkNoShow => reason is
                AppointmentStatusReason.ManualNoShow or
                AppointmentStatusReason.AutomaticNoShow,
            _ => false
        };

        if (!isValid)
        {
            throw new ArgumentException(
                $"Status reason {reason} is invalid for lifecycle action {action}.",
                nameof(reason));
        }
    }
}
