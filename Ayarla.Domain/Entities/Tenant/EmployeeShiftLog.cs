using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Entities.Tenant;

public class EmployeeShiftLog : BaseEntity
{
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;
    public DateTime CheckInTime { get; set; }
    public DateTime?  CheckOutTime { get; set; }
}