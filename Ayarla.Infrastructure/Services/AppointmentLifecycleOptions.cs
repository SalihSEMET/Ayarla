namespace Ayarla.Infrastructure.Services;

public sealed class AppointmentLifecycleOptions
{
    public const string SectionName = "AppointmentLifecycle";

    public int PendingApprovalSlaMinutes { get; set; } = 720;
    public int CustomerCancellationCutoffMinutes { get; set; } = 120;
    public int ExpiryBatchSize { get; set; } = 100;
}
