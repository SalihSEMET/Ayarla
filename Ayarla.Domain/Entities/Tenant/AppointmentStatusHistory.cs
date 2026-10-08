using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public sealed class AppointmentStatusHistory : ITenantOwned
{
    private static readonly AppointmentStatusReason[] NoteRequiredReasons =
    [
        AppointmentStatusReason.RejectedByBusiness,
        AppointmentStatusReason.CanceledByCustomer,
        AppointmentStatusReason.CanceledByBusiness,
        AppointmentStatusReason.ManualNoShow
    ];

    private AppointmentStatusHistory()
    {
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid AppointmentId { get; private set; }
    public Appointment Appointment { get; private set; } = null!;
    public AppointmentStatus? FromStatus { get; private set; }
    public AppointmentStatus ToStatus { get; private set; }
    public AppointmentActorType ActorType { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public AppUser? ActorUser { get; private set; }
    public AppointmentStatusReason Reason { get; private set; }
    public string? ReasonNote { get; private set; }
    public DateTime ChangedAtUtc { get; private set; }

    internal static AppointmentStatusHistory Create(
        Guid tenantId,
        Guid appointmentId,
        AppointmentStatus? fromStatus,
        AppointmentStatus toStatus,
        AppointmentActorType actorType,
        Guid? actorUserId,
        AppointmentStatusReason reason,
        string? reasonNote,
        DateTime changedAtUtc)
    {
        if (tenantId == Guid.Empty || appointmentId == Guid.Empty)
        {
            throw new ArgumentException("Appointment status history identifiers are required.");
        }

        if (fromStatus.HasValue && !Enum.IsDefined(fromStatus.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(fromStatus));
        }

        if (!Enum.IsDefined(toStatus))
        {
            throw new ArgumentOutOfRangeException(nameof(toStatus));
        }

        if (fromStatus == toStatus)
        {
            throw new ArgumentException("A status history entry must change the appointment status.");
        }

        if (!Enum.IsDefined(actorType))
        {
            throw new ArgumentOutOfRangeException(nameof(actorType));
        }

        if (actorType == AppointmentActorType.System)
        {
            if (actorUserId.HasValue)
            {
                throw new ArgumentException("A system status change cannot have an actor user.");
            }
        }
        else if (!actorUserId.HasValue || actorUserId.Value == Guid.Empty)
        {
            throw new ArgumentException("A user actor is required for this status change.");
        }

        if (!Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason));
        }

        if (changedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Status history timestamps must use UTC.", nameof(changedAtUtc));
        }

        EnsureReasonTargetsStatus(fromStatus, toStatus, reason);
        var normalizedReasonNote = NormalizeReasonNote(reason, reasonNote);

        return new AppointmentStatusHistory
        {
            TenantId = tenantId,
            AppointmentId = appointmentId,
            FromStatus = fromStatus,
            ToStatus = toStatus,
            ActorType = actorType,
            ActorUserId = actorUserId,
            Reason = reason,
            ReasonNote = normalizedReasonNote,
            ChangedAtUtc = changedAtUtc
        };
    }

    private static void EnsureReasonTargetsStatus(
        AppointmentStatus? fromStatus,
        AppointmentStatus toStatus,
        AppointmentStatusReason reason)
    {
        if (reason == AppointmentStatusReason.LegacyImport)
        {
            return;
        }

        var isValid = reason switch
        {
            AppointmentStatusReason.Created =>
                fromStatus is null && toStatus == AppointmentStatus.Pending,
            AppointmentStatusReason.Rescheduled => fromStatus == AppointmentStatus.Approved && toStatus == AppointmentStatus.Pending,
            AppointmentStatusReason.Approved => toStatus == AppointmentStatus.Approved,
            AppointmentStatusReason.RejectedByBusiness or
            AppointmentStatusReason.CanceledByCustomer or
            AppointmentStatusReason.CanceledByBusiness or
            AppointmentStatusReason.ApprovalExpired => toStatus == AppointmentStatus.Canceled,
            AppointmentStatusReason.CheckedIn => toStatus == AppointmentStatus.CheckedIn,
            AppointmentStatusReason.ServiceStarted => toStatus == AppointmentStatus.InProgress,
            AppointmentStatusReason.ServiceCompleted => toStatus == AppointmentStatus.Completed,
            AppointmentStatusReason.ManualNoShow or
            AppointmentStatusReason.AutomaticNoShow => toStatus == AppointmentStatus.NoShow,
            _ => false
        };

        if (!isValid)
        {
            throw new ArgumentException(
                $"Status reason {reason} cannot produce appointment status {toStatus}.",
                nameof(reason));
        }
    }

    private static string? NormalizeReasonNote(
        AppointmentStatusReason reason,
        string? reasonNote)
    {
        var normalized = string.IsNullOrWhiteSpace(reasonNote) ? null : reasonNote.Trim();
        if (NoteRequiredReasons.Contains(reason) && normalized is null)
        {
            throw new ArgumentException(
                $"A reason note is required for appointment status reason {reason}.",
                nameof(reasonNote));
        }

        if (normalized?.Length > 500)
        {
            throw new ArgumentException(
                "Appointment status reason notes cannot exceed 500 characters.",
                nameof(reasonNote));
        }

        return normalized;
    }
}
