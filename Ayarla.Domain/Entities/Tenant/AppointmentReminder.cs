using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public sealed class AppointmentReminder : BaseEntity, ITenantOwned
{
    private AppointmentReminder()
    {
    }

    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid AppointmentId { get; private set; }
    public Appointment Appointment { get; private set; } = null!;
    public Guid RecipientUserId { get; private set; }
    public AppUser RecipientUser { get; private set; } = null!;
    public AppointmentReminderType Type { get; private set; }
    public DateTime DueAtUtc { get; private set; }
    public DateTime AppointmentStartAtUtc { get; private set; }
    public Guid ScheduleRevision { get; private set; }
    public string? BackgroundJobId { get; private set; }
    public ReminderDeliveryStatus Status { get; private set; } = ReminderDeliveryStatus.Pending;
    public int AttemptCount { get; private set; }
    public DateTime? LastAttemptAtUtc { get; private set; }
    public DateTime? DeliveredAtUtc { get; private set; }
    public string? LastError { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static AppointmentReminder Create(
        Guid tenantId,
        Guid appointmentId,
        Guid recipientUserId,
        AppointmentReminderType type,
        DateTime dueAtUtc,
        DateTime appointmentStartAtUtc,
        Guid scheduleRevision = default)
    {
        if (tenantId == Guid.Empty || appointmentId == Guid.Empty || recipientUserId == Guid.Empty)
        {
            throw new ArgumentException("Reminder identifiers are required.");
        }

        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type));
        }

        ValidateUtc(dueAtUtc, nameof(dueAtUtc));
        ValidateUtc(appointmentStartAtUtc, nameof(appointmentStartAtUtc));
        if (dueAtUtc >= appointmentStartAtUtc)
        {
            throw new ArgumentException(
                "Reminder due time must precede the appointment.",
                nameof(dueAtUtc));
        }

        return new AppointmentReminder
        {
            TenantId = tenantId,
            AppointmentId = appointmentId,
            RecipientUserId = recipientUserId,
            Type = type,
            DueAtUtc = dueAtUtc,
            AppointmentStartAtUtc = appointmentStartAtUtc,
            ScheduleRevision = scheduleRevision
        };
    }

    public void AttachBackgroundJob(string backgroundJobId, DateTime scheduledAtUtc)
    {
        if (string.IsNullOrWhiteSpace(backgroundJobId))
        {
            throw new ArgumentException("Background job ID is required.", nameof(backgroundJobId));
        }

        ValidateUtc(scheduledAtUtc, nameof(scheduledAtUtc));
        BackgroundJobId = backgroundJobId.Trim();
        UpdatedAt = scheduledAtUtc;
    }

    public bool BeginAttempt(DateTime attemptedAtUtc)
    {
        ValidateUtc(attemptedAtUtc, nameof(attemptedAtUtc));
        if (Status is ReminderDeliveryStatus.Delivered or ReminderDeliveryStatus.Suppressed)
        {
            return false;
        }

        Status = ReminderDeliveryStatus.Processing;
        AttemptCount++;
        LastAttemptAtUtc = attemptedAtUtc;
        LastError = null;
        UpdatedAt = attemptedAtUtc;
        return true;
    }

    public void MarkDelivered(DateTime deliveredAtUtc)
    {
        ValidateUtc(deliveredAtUtc, nameof(deliveredAtUtc));
        if (Status != ReminderDeliveryStatus.Processing)
        {
            throw new InvalidOperationException("Only a processing reminder can be delivered.");
        }

        Status = ReminderDeliveryStatus.Delivered;
        DeliveredAtUtc = deliveredAtUtc;
        LastError = null;
        UpdatedAt = deliveredAtUtc;
    }

    public void MarkFailed(string error, DateTime failedAtUtc)
    {
        ValidateUtc(failedAtUtc, nameof(failedAtUtc));
        if (string.IsNullOrWhiteSpace(error))
        {
            throw new ArgumentException("Failure reason is required.", nameof(error));
        }

        Status = ReminderDeliveryStatus.Failed;
        LastError = error.Trim();
        UpdatedAt = failedAtUtc;
    }

    public void Suppress(DateTime suppressedAtUtc)
    {
        ValidateUtc(suppressedAtUtc, nameof(suppressedAtUtc));
        Status = ReminderDeliveryStatus.Suppressed;
        LastError = null;
        UpdatedAt = suppressedAtUtc;
    }

    private static void ValidateUtc(DateTime value, string parameterName)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Reminder timestamps must use UTC.", parameterName);
        }
    }
}
