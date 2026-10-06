using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public class Review : BaseEntity, ITenantOwned
{
    public bool IsModerationHidden { get; set; }
    public Guid TenantId { get; set; }
    public SharedTenant Tenant { get; set; } = null!;
    public Guid AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;
    public Guid CustomerId { get; set; }
    public AppUser Customer { get; set; } = null!;
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;
    public int Rating { get; set; } 
    public string? Comment { get; set; }
}
