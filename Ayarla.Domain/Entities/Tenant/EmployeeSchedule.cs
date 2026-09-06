using Ayarla.Domain.Common;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public class EmployeeSchedule : BaseEntity, ITenantOwned
{
    private EmployeeSchedule()
    {
    }

    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid EmployeeId { get; private set; }
    public Employee Employee { get; private set; } = null!;
    public DateOnly WorkDate { get; private set; }
    public TimeOnly StartsAt { get; private set; }
    public TimeOnly EndsAt { get; private set; }
    public string? Notes { get; private set; }

    public static EmployeeSchedule Create(
        Guid tenantId,
        Guid employeeId,
        DateOnly workDate,
        TimeOnly startsAt,
        TimeOnly endsAt,
        string? notes = null)
    {
        Validate(tenantId, employeeId, startsAt, endsAt);
        return new EmployeeSchedule
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            WorkDate = workDate,
            StartsAt = startsAt,
            EndsAt = endsAt,
            Notes = NormalizeNotes(notes)
        };
    }

    public void Update(
        DateOnly workDate,
        TimeOnly startsAt,
        TimeOnly endsAt,
        string? notes,
        DateTime changedAtUtc)
    {
        Validate(TenantId, EmployeeId, startsAt, endsAt);
        if (changedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Change timestamp must use UTC.", nameof(changedAtUtc));
        }

        WorkDate = workDate;
        StartsAt = startsAt;
        EndsAt = endsAt;
        Notes = NormalizeNotes(notes);
        UpdatedAt = changedAtUtc;
    }

    private static void Validate(
        Guid tenantId,
        Guid employeeId,
        TimeOnly startsAt,
        TimeOnly endsAt)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant ID is required.", nameof(tenantId));
        }

        if (employeeId == Guid.Empty)
        {
            throw new ArgumentException("Employee ID is required.", nameof(employeeId));
        }

        if (endsAt <= startsAt)
        {
            throw new ArgumentException("Schedule end time must be after its start time.", nameof(endsAt));
        }
    }

    private static string? NormalizeNotes(string? notes) =>
        string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
}
