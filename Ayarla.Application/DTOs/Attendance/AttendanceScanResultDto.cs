using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.Attendance;

public sealed class AttendanceScanResultDto
{
    public Guid ShiftId { get; set; }
    public AttendanceAction Action { get; set; }
    public DateTimeOffset CheckedInAtUtc { get; set; }
    public DateTimeOffset? CheckedOutAtUtc { get; set; }
}
