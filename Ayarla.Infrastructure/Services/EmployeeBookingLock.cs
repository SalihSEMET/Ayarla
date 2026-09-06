using Ayarla.Application.Exceptions;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

internal static class EmployeeBookingLock
{
    public static async Task AcquireAsync(
        AppDbContext context,
        Guid tenantId,
        Guid employeeId)
    {
        var lockedEmployees = await context.Employees
            .IgnoreQueryFilters()
            .Where(employee =>
                employee.TenantId == tenantId &&
                employee.Id == employeeId &&
                employee.IsActive)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                employee => employee.BookingRevision,
                employee => employee.BookingRevision + 1));
        if (lockedEmployees != 1)
        {
            throw new ResourceNotFoundException("Active employee not found.");
        }
    }
}
