using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Entities.Shared;

public class AppUser : BaseEntity
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role {get; set;}
    public Guid? TenantId { get; set; }
    public string NormalizedEmail { get; set; } = string.Empty;
    public ICollection<UserRoleAssignment> RoleAssignments { get; set; } = new List<UserRoleAssignment>();
    public ICollection<AuthSession> Sessions { get; set; } = new List<AuthSession>();
}
