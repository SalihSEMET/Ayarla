using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;
namespace Ayarla.Domain.Entities.Tenant;

public class EmployeeService : BaseEntity
{
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;
    public string ServiceName { get; set; } = string.Empty;
    public int DurationInMinutes { get; set; }
    public decimal Price { get; set; }
    public bool IsApprovedByManager { get; set; } = false;
}