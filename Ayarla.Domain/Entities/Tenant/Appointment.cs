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
    public Guid EmployeeId { get; private set; }
    public Employee Employee { get; private set; } = null!;
    public Guid EmployeeServiceId { get; private set; }
    public EmployeeService EmployeeService { get; private set; } = null!;
    public DateTime StartAtUtc { get; private set; }
    public DateTime EndAtUtc { get; private set; }
    public DateTime ReservedUntilUtc { get; private set; }
    public AppointmentStatus Status { get; private set; } = AppointmentStatus.Pending;
    public decimal TotalPrice { get; private set; }
    public string? CustomerNote { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public ICollection<Review> Reviews { get; private set; } = new List<Review>();
    public ICollection<AppointmentReminder> Reminders { get; private set; } = new List<AppointmentReminder>();

    public bool BlocksAvailability =>
        IsActive && Status is AppointmentStatus.Pending or AppointmentStatus.Approved;

    public static Appointment Create(
        Guid tenantId,
        Guid customerId,
        Guid employeeId,
        Guid employeeServiceId,
        DateTime startAtUtc,
        DateTime endAtUtc,
        DateTime reservedUntilUtc,
        decimal totalPrice,
        string? customerNote)
    {
        if (tenantId == Guid.Empty || customerId == Guid.Empty || employeeId == Guid.Empty ||
            employeeServiceId == Guid.Empty)
        {
            throw new ArgumentException("Appointment identifiers are required.");
        }

        if (startAtUtc.Kind != DateTimeKind.Utc || endAtUtc.Kind != DateTimeKind.Utc ||
            reservedUntilUtc.Kind != DateTimeKind.Utc)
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

        if (totalPrice < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalPrice), "Price cannot be negative.");
        }

        return new Appointment
        {
            TenantId = tenantId,
            CustomerId = customerId,
            EmployeeId = employeeId,
            EmployeeServiceId = employeeServiceId,
            StartAtUtc = startAtUtc,
            EndAtUtc = endAtUtc,
            ReservedUntilUtc = reservedUntilUtc,
            TotalPrice = totalPrice,
            CustomerNote = string.IsNullOrWhiteSpace(customerNote) ? null : customerNote.Trim()
        };
    }

    public void TransitionTo(AppointmentStatus newStatus, DateTime changedAtUtc)
    {
        if (changedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Status timestamp must use UTC.", nameof(changedAtUtc));
        }

        var isAllowed = Status switch
        {
            AppointmentStatus.Pending => newStatus is AppointmentStatus.Approved or AppointmentStatus.Canceled,
            AppointmentStatus.Approved => newStatus is
                AppointmentStatus.Completed or AppointmentStatus.Canceled or AppointmentStatus.NoShow,
            _ => false
        };
        if (!isAllowed)
        {
            throw new InvalidOperationException(
                $"Appointment cannot transition from {Status} to {newStatus}.");
        }

        Status = newStatus;
        UpdatedAt = changedAtUtc;
    }
}
