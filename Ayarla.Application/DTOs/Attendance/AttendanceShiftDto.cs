namespace Ayarla.Application.DTOs.Attendance;

public sealed class AttendanceShiftDto
{
    public Guid ShiftId { get; set; }
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public DateTimeOffset CheckedInAtUtc { get; set; }
    public DateTimeOffset? CheckedOutAtUtc { get; set; }
    public bool IsOpen { get; set; }
}
