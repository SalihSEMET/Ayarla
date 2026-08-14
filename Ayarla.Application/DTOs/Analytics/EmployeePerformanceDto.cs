namespace Ayarla.Application.DTOs.Analytics;

public class EmployeePerformanceDto
{
    public string EmployeeName { get; set; } = string.Empty;
    public int AppointmentCount { get; set; }
    public decimal RevenueGenerated { get; set; }
}