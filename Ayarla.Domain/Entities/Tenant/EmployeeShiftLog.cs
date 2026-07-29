using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Tenant;

public class EmployeeShiftLog : BaseEntity
{
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;
    
    public DateTime ShiftDate { get; set; } 
    public TimeSpan StartTime { get; set; } 
    public TimeSpan EndTime { get; set; } 
    public string? Notes { get; set; } 
}