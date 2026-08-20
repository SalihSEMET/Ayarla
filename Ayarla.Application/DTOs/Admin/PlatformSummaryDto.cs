namespace Ayarla.Application.DTOs.Admin;

public sealed class PlatformSummaryDto
{
    public int ActiveBusinesses { get; set; }
    public int ActiveUsers { get; set; }
    public int TotalAppointments { get; set; }
    public int CompletedAppointments { get; set; }
    public int PendingAppointments { get; set; }
    public int FailedReminders { get; set; }
    public decimal CompletedTransactionVolume { get; set; }
}
