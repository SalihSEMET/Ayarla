namespace Ayarla.Application.DTOs.Queue;

public sealed class JoinQueueDto
{
    public Guid BusinessId { get; set; }
    public Guid EmployeeServiceId { get; set; }
}
