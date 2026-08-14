namespace Ayarla.Application.DTOs.Analytics;

public class DashboardStatsDto
{
    public decimal TotalRevenue { get; set; }
    public int TotalAppointments { get; set; }
    public int CompletedAppointments { get; set; }
    public int CanceledAppointments { get; set; }
}