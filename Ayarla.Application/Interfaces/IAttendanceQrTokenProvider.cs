using Ayarla.Application.Models.Attendance;

namespace Ayarla.Application.Interfaces;

public interface IAttendanceQrTokenProvider
{
    int RefreshIntervalSeconds { get; }
    AttendanceQrTokenResult Issue(Guid businessId);
    AttendanceQrTokenResult Validate(string token);
}
