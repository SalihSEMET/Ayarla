namespace Ayarla.Application.Models.Attendance;

public sealed record AttendanceQrTokenResult(
    string Token,
    Guid BusinessId,
    Guid TokenId,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc);
