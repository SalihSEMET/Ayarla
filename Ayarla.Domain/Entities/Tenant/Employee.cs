using Ayarla.Domain.Common;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public class Employee : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }
    public SharedTenant Tenant { get; set; } = null!;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public ICollection<EmployeeService> Services { get; set; } = new List<EmployeeService>();
    public ICollection<EmployeeShiftLog> ShiftLogs { get; set; } = new List<EmployeeShiftLog>();
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
    public ICollection<Review> Reviews { get; set; } = new List<Review>();
}
