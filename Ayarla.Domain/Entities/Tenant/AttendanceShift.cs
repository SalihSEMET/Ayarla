using Ayarla.Domain.Common;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public sealed class AttendanceShift : BaseEntity, ITenantOwned
{
    private AttendanceShift()
    {
    }

    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid EmployeeId { get; private set; }
    public Employee Employee { get; private set; } = null!;
    public DateTime CheckedInAtUtc { get; private set; }
    public DateTime? CheckedOutAtUtc { get; private set; }
    public ICollection<AttendanceScan> Scans { get; private set; } = new List<AttendanceScan>();

    public bool IsOpen => IsActive && CheckedOutAtUtc is null;

    public static AttendanceShift Start(Guid tenantId, Guid employeeId, DateTime checkedInAtUtc)
    {
        ValidateIdentifiers(tenantId, employeeId);
        ValidateUtc(checkedInAtUtc, nameof(checkedInAtUtc));

        return new AttendanceShift
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            CheckedInAtUtc = checkedInAtUtc
        };
    }

    public void CheckOut(DateTime checkedOutAtUtc)
    {
        ValidateUtc(checkedOutAtUtc, nameof(checkedOutAtUtc));
        if (CheckedOutAtUtc.HasValue)
        {
            throw new InvalidOperationException("The attendance shift is already closed.");
        }

        if (checkedOutAtUtc <= CheckedInAtUtc)
        {
            throw new ArgumentException(
                "Check-out must be after check-in.",
                nameof(checkedOutAtUtc));
        }

        CheckedOutAtUtc = checkedOutAtUtc;
        UpdatedAt = checkedOutAtUtc;
    }

    private static void ValidateIdentifiers(Guid tenantId, Guid employeeId)
    {
        if (tenantId == Guid.Empty || employeeId == Guid.Empty)
        {
            throw new ArgumentException("Attendance identifiers are required.");
        }
    }

    private static void ValidateUtc(DateTime value, string parameterName)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Attendance timestamps must use UTC.", parameterName);
        }
    }
}
