namespace Ayarla.Application.DTOs.EmployeeService;

public class EmployeeServiceDto
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public int DurationInMinutes { get; set; }
    public decimal Price { get; set; }
    public bool IsApprovedByManager { get; set; }
    public bool IsActive { get; set; }
}