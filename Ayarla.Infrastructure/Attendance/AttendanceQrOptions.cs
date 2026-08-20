namespace Ayarla.Infrastructure.Attendance;

public sealed class AttendanceQrOptions
{
    public const string SectionName = "AttendanceQr";

    public string SigningKey { get; set; } = string.Empty;
    public int RefreshIntervalSeconds { get; set; } = 30;
    public int TokenLifetimeSeconds { get; set; } = 45;
    public int AllowedClockSkewSeconds { get; set; } = 5;
}
