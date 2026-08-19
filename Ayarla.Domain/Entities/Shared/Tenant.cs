using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Entities.Shared;

public class Tenant : BaseEntity
{
    private Tenant()
    {
    }

    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public SubscriptionPlan SubscriptionPlan { get; private set; } = SubscriptionPlan.Basic;
    public ICollection<Business> Businesses { get; private set; } = new List<Business>();
    public ICollection<UserRoleAssignment> RoleAssignments { get; private set; } = new List<UserRoleAssignment>();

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
