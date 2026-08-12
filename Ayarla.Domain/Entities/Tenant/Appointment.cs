using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Entities.Tenant;

public class Appointment : BaseEntity
{
    public Guid CustomerId { get; set; }
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;
    public Guid EmployeeServiceId { get; set; }
    public EmployeeService EmployeeService { get; set; } = null!;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Pending;
    public decimal TotalPrice { get; set; }
    public string? CustomerNote { get; set; }
}
