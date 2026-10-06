using Ayarla.Application.Exceptions;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

internal static class CustomerBookingLock
{
    public static async Task AcquireAsync(
        AppDbContext context,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var lockedCustomers = await context.Users
            .IgnoreQueryFilters()
            .Where(customer => customer.Id == customerId && customer.IsActive && !customer.IsTrustSuspended)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    customer => customer.AppointmentBookingRevision,
                    customer => customer.AppointmentBookingRevision + 1),
                cancellationToken);
        if (lockedCustomers != 1)
        {
            throw new ResourceNotFoundException("Active customer not found.");
        }
    }
}
