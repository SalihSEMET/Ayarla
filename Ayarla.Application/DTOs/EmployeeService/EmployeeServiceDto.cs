using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.EmployeeService;

public class EmployeeServiceDto
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public int ProposedDurationInMinutes { get; set; }
    public int ProposedBufferInMinutes { get; set; }
    public int? DurationInMinutes { get; set; }
    public int? BufferInMinutes { get; set; }
    public decimal? Price { get; set; }
    public ServiceApprovalStatus ApprovalStatus { get; set; }
    public string? RejectionReason { get; set; }
    public bool IsActive { get; set; }
}
