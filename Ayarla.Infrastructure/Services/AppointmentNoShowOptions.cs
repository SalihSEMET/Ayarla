namespace Ayarla.Infrastructure.Services;

public sealed class AppointmentNoShowOptions
{
    public const string SectionName = "NoShowAutomation";

    public int GracePeriodMinutes { get; set; } = 15;
    public int BatchSize { get; set; } = 100;
}
