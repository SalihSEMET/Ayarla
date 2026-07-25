using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;
namespace Ayarla.Domain.Entities.Tenant;

public class Employee : BaseEntity
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public ICollection<EmployeeService> Services {get; set;} = new List<EmployeeService>();
    
}