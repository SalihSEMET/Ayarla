namespace Ayarla.Application.DTOs.Discovery;

public class PublicServiceDto
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public string Description { get; set; } = "";
    public int DurationInMinutes { get; set; }
    public int BufferInMinutes { get; set; }
    public decimal Price { get; set; }
    public bool QueueEnabled { get; set; }
}
