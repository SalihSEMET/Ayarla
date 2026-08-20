using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public sealed class AttendanceScan : BaseEntity, ITenantOwned
{
    private AttendanceScan()
    {
    }

    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid AttendanceShiftId { get; private set; }
    public AttendanceShift AttendanceShift { get; private set; } = null!;
    public Guid EmployeeId { get; private set; }
    public Employee Employee { get; private set; } = null!;
    public Guid TokenId { get; private set; }
    public AttendanceAction Action { get; private set; }
    public DateTime ScannedAtUtc { get; private set; }

    public static AttendanceScan Record(
        Guid tenantId,
        Guid attendanceShiftId,
        Guid employeeId,
        Guid tokenId,
        AttendanceAction action,
        DateTime scannedAtUtc)
    {
        if (tenantId == Guid.Empty || attendanceShiftId == Guid.Empty ||
            employeeId == Guid.Empty || tokenId == Guid.Empty)
        {
            throw new ArgumentException("Attendance scan identifiers are required.");
        }

        if (!Enum.IsDefined(action))
        {
            throw new ArgumentOutOfRangeException(nameof(action));
        }

        if (scannedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Attendance timestamps must use UTC.", nameof(scannedAtUtc));
        }

        return new AttendanceScan
        {
            TenantId = tenantId,
            AttendanceShiftId = attendanceShiftId,
            EmployeeId = employeeId,
            TokenId = tokenId,
            Action = action,
            ScannedAtUtc = scannedAtUtc
        };
    }
}
