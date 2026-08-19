namespace Ayarla.Application.DTOs.Dashboard;

public class TenantAppointmentDto
{
    public Guid Id { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;
    public DateTime StartAtUtc { get; set; }
    public DateTime EndAtUtc { get; set; }
    public int Status { get; set; }
    public decimal TotalPrice { get; set; }
    public string? CustomerNote { get; set; }
}
