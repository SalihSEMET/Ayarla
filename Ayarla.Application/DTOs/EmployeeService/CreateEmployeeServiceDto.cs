namespace Ayarla.Application.DTOs.EmployeeService;

public class CreateEmployeeServiceDto
{
    public Guid EmployeeId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public int DuractionInMinutes { get; set; }
    public decimal Price { get; set; }
}