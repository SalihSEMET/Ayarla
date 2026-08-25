using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Tenant;

namespace Ayarla.Domain.Entities.Shared;

public class Tenant : BaseEntity
{
    private Tenant()
    {
    }

    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public ICollection<Business> Businesses { get; private set; } = new List<Business>();
    public ICollection<UserRoleAssignment> RoleAssignments { get; private set; } = new List<UserRoleAssignment>();
    public ICollection<Employee> Employees { get; private set; } = new List<Employee>();
    public ICollection<EmployeeService> EmployeeServices { get; private set; } = new List<EmployeeService>();
    public ICollection<EmployeeSchedule> EmployeeSchedules { get; private set; } = new List<EmployeeSchedule>();
    public ICollection<Appointment> Appointments { get; private set; } = new List<Appointment>();
    public ICollection<Review> Reviews { get; private set; } = new List<Review>();
    public ICollection<AttendanceShift> AttendanceShifts { get; private set; } = new List<AttendanceShift>();
    public ICollection<AttendanceScan> AttendanceScans { get; private set; } = new List<AttendanceScan>();
    public ICollection<Conversation> Conversations { get; private set; } = new List<Conversation>();
    public ICollection<ChatMessage> ChatMessages { get; private set; } = new List<ChatMessage>();
    public ICollection<AppointmentReminder> AppointmentReminders { get; private set; } = new List<AppointmentReminder>();
    public ICollection<EmployeeQueuePolicy> EmployeeQueuePolicies { get; private set; } = new List<EmployeeQueuePolicy>();
    public ICollection<QueueEntry> QueueEntries { get; private set; } = new List<QueueEntry>();

    public static Tenant Create(string name, string slug)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Tenant name is required.", nameof(name));
        }

        if (string.IsNullOrWhiteSpace(slug))
        {
            throw new ArgumentException("Tenant slug is required.", nameof(slug));
        }

        return new Tenant
        {
            Name = name.Trim(),
            Slug = slug.Trim().ToLowerInvariant()
        };
    }
}
