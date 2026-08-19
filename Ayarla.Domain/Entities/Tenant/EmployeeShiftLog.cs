using Ayarla.Domain.Common;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public class EmployeeShiftLog : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }
    public SharedTenant Tenant { get; set; } = null!;
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;
    public DateTime ShiftDate { get; set; } 
    public TimeSpan StartTime { get; set; } 
    public TimeSpan EndTime { get; set; } 
    public string? Notes { get; set; } 
}
