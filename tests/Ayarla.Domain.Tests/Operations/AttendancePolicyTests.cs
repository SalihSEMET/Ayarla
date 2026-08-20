using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Tests.Operations;

public sealed class AttendancePolicyTests
{
    [Fact]
    public void Shift_requires_utc_and_can_close_only_once()
    {
        var tenantId = Guid.CreateVersion7();
        var employeeId = Guid.CreateVersion7();
        var checkedInAtUtc = new DateTime(2030, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var shift = AttendanceShift.Start(tenantId, employeeId, checkedInAtUtc);

        Assert.True(shift.IsOpen);
        Assert.Throws<ArgumentException>(() =>
            shift.CheckOut(DateTime.SpecifyKind(checkedInAtUtc.AddHours(1), DateTimeKind.Local)));

        shift.CheckOut(checkedInAtUtc.AddHours(8));

        Assert.False(shift.IsOpen);
        Assert.Equal(checkedInAtUtc.AddHours(8), shift.CheckedOutAtUtc);
        Assert.Throws<InvalidOperationException>(() => shift.CheckOut(checkedInAtUtc.AddHours(9)));
    }

    [Fact]
    public void Scan_records_a_single_valid_attendance_action()
    {
        var scannedAtUtc = new DateTime(2030, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var scan = AttendanceScan.Record(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            AttendanceAction.CheckIn,
            scannedAtUtc);

        Assert.Equal(AttendanceAction.CheckIn, scan.Action);
        Assert.Equal(scannedAtUtc, scan.ScannedAtUtc);
        Assert.Throws<ArgumentOutOfRangeException>(() => AttendanceScan.Record(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            (AttendanceAction)99,
            scannedAtUtc));
    }
}
