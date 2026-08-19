using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Entities.Shared;

public class UserRoleAssignment : BaseEntity
{
    private UserRoleAssignment()
    {
    }

    public Guid UserId { get; private set; }
    public AppUser User { get; private set; } = null!;
    public Guid? TenantId { get; private set; }
    public Tenant? Tenant { get; private set; }
    public UserRole Role { get; private set; }

    public static UserRoleAssignment Create(Guid userId, UserRole role, Guid? tenantId = null)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User ID is required.", nameof(userId));
        }

        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "A valid role is required.");
        }

        var isTenantRole = role is UserRole.BusinessOwner or UserRole.Employee;
        if (isTenantRole && tenantId is null)
        {
            throw new ArgumentException("A tenant role requires a tenant ID.", nameof(tenantId));
        }

        if (!isTenantRole && tenantId is not null)
        {
            throw new ArgumentException("A platform role cannot be scoped to a tenant.", nameof(tenantId));
        }

        return new UserRoleAssignment
        {
            UserId = userId,
            TenantId = tenantId,
            Role = role
        };
    }
}
