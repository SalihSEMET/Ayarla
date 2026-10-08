using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public class Employee : BaseEntity, ITenantOwned
{
    private Employee()
    {
    }

    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid UserId { get; private set; }
    public AppUser User { get; private set; } = null!;
    public string Title { get; private set; } = string.Empty;
    public string Biography { get; set; } = "";
    public long BookingRevision { get; private set; }
    public long AttendanceRevision { get; private set; }
    public Ayarla.Domain.Enums.BusinessPermission OperationPermissions { get; private set; }

    public void SetOperationPermissions(Ayarla.Domain.Enums.BusinessPermission permissions, DateTime nowUtc)
    {
        if ((permissions & ~Ayarla.Domain.Enums.BusinessPermission.All) != 0 || nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Invalid operational permissions or timestamp.");
        OperationPermissions = permissions;
        UpdatedAt = nowUtc;
    }
    public ICollection<EmployeeService> Services { get; private set; } = new List<EmployeeService>();
    public ICollection<EmployeeSchedule> Schedules { get; private set; } = new List<EmployeeSchedule>();
    public ICollection<Appointment> Appointments { get; private set; } = new List<Appointment>();
    public ICollection<Review> Reviews { get; private set; } = new List<Review>();
    public ICollection<AttendanceShift> AttendanceShifts { get; private set; } = new List<AttendanceShift>();
    public ICollection<AttendanceScan> AttendanceScans { get; private set; } = new List<AttendanceScan>();
    public ICollection<EmployeeQueuePolicy> QueuePolicies { get; private set; } = new List<EmployeeQueuePolicy>();
    public ICollection<QueueEntry> QueueEntries { get; private set; } = new List<QueueEntry>();

    public static Employee Create(Guid tenantId, Guid userId, string title)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant ID is required.", nameof(tenantId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User ID is required.", nameof(userId));
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("Employee title is required.", nameof(title));
        }

        return new Employee
        {
            TenantId = tenantId,
            UserId = userId,
            Title = title.Trim()
        };
    }

    public void UpdateTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("Employee title is required.", nameof(title));
        }

        Title = title.Trim();
        UpdatedAt = DateTime.UtcNow;
    }
}
