using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public class Appointment : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }
    public SharedTenant Tenant { get; set; } = null!;
    public Guid CustomerId { get; set; }
    public AppUser Customer { get; set; } = null!;
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;
    public Guid EmployeeServiceId { get; set; }
    public EmployeeService EmployeeService { get; set; } = null!;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Pending;
    public decimal TotalPrice { get; set; }
    public string? CustomerNote { get; set; }
    public ICollection<Review> Reviews { get; set; } = new List<Review>();
}
