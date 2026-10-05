namespace Ayarla.Infrastructure.Services;

public sealed class QueueLifecycleOptions
{
    public const string SectionName = "QueueLifecycle";

    public int CalledTimeoutMinutes { get; set; } = 5;
    public int BatchSize { get; set; } = 100;
}
