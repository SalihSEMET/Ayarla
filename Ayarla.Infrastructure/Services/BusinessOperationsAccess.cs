using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Exceptions;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

internal static class BusinessOperationsAccess
{
    public static async Task<StaffOperationsAccessDto> RequireAsync(AppDbContext db, Guid actor,
        BusinessPermission permission, CancellationToken ct, bool ownerOnly = false)
    {
        var tenant = db.TenantId ?? throw new ForbiddenException("Select a business workspace first.");
        var business = await db.Businesses.AsNoTracking().Where(x => x.TenantId == tenant &&
            x.Tenant.IsActive && x.Owner.IsActive && !x.Owner.IsTrustSuspended).SingleOrDefaultAsync(ct)
            ?? throw new ForbiddenException("Active business access is required.");
        var roles = await db.UserRoleAssignments.AsNoTracking().Where(x => x.UserId == actor &&
            x.TenantId == tenant && x.User.IsActive && !x.User.IsTrustSuspended).Select(x => x.Role).ToListAsync(ct);
        var owner = business.OwnerId == actor && roles.Contains(UserRole.BusinessOwner);
        var permissions = owner ? BusinessPermission.All : roles.Contains(UserRole.Employee)
            ? await db.Employees.AsNoTracking().Where(x => x.UserId == actor).Select(x => x.OperationPermissions).SingleOrDefaultAsync(ct)
            : BusinessPermission.None;
        if ((!owner && ownerOnly) || (!owner && !roles.Contains(UserRole.Employee)) ||
            (permissions & permission) != permission)
            throw new ForbiddenException("This workspace permission has not been granted.");
        return new(tenant, business.Id, business.Name, business.TimeZoneId, owner, permissions);
    }
}
