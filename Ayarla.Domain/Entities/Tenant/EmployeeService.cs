using Ayarla.Domain.Common;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public class EmployeeService : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }
    public SharedTenant Tenant { get; set; } = null!;
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;
    public string ServiceName { get; set; } = string.Empty;
    public int DurationInMinutes { get; set; }
    public decimal Price { get; set; }
    public bool IsApprovedByManager { get; set; }
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
