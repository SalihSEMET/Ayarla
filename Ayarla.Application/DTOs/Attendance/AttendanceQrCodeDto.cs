namespace Ayarla.Application.DTOs.Attendance;

public sealed class AttendanceQrCodeDto
{
    public string Token { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public int RefreshAfterSeconds { get; set; }
}
