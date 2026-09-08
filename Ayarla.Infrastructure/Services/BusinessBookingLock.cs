using Ayarla.Application.Exceptions;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

internal static class BusinessBookingLock
{
    public static Task AcquireByIdAsync(AppDbContext context, Guid businessId) =>
        AcquireAsync(context, business => business.Id == businessId && business.IsActive);

    public static Task AcquireByTenantAsync(AppDbContext context, Guid tenantId) =>
        AcquireAsync(context, business => business.TenantId == tenantId && business.IsActive);

    private static async Task AcquireAsync(
        AppDbContext context,
        System.Linq.Expressions.Expression<Func<Ayarla.Domain.Entities.Shared.Business, bool>>
            predicate)
    {
        var lockedBusinesses = await context.Businesses
            .IgnoreQueryFilters()
            .Where(predicate)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                business => business.ReviewCount,
                business => business.ReviewCount));
        if (lockedBusinesses != 1)
        {
            throw new ResourceNotFoundException("Active business not found.");
        }
    }
}
