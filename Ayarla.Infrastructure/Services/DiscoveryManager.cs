using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class DiscoveryManager : IDiscoveryManager
{
    private readonly AppDbContext _context;

    public DiscoveryManager(AppDbContext context)
    {
        _context = context;
    }

    public async Task<List<PublicBusinessDto>> GetAllBusinessesAsync(string? city = null)
    {
        var query = _context.Businesses.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(city))
        {
            var normalizedCity = city.Trim().ToUpper();
            query = query.Where(business => business.City.ToUpper() == normalizedCity);
        }

        return await query
            .OrderBy(business => business.Name)
            .Select(business => new PublicBusinessDto
            {
                TenantId = business.TenantId,
                BusinessName = business.Name,
                Category = business.Category,
                City = business.City,
                District = business.District,
                Neighborhood = business.Neighborhood
            })
            .ToListAsync();
    }

    public Task<List<PublicEmployeeDto>> GetEmployeesByTenantAsync(Guid tenantId) =>
        _context.Employees
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(employee => employee.TenantId == tenantId && employee.IsActive)
            .OrderBy(employee => employee.FirstName)
            .ThenBy(employee => employee.LastName)
            .Select(employee => new PublicEmployeeDto
            {
                Id = employee.Id,
                FirstName = employee.FirstName,
                LastName = employee.LastName,
                Title = employee.Title
            })
            .ToListAsync();

    public Task<List<PublicServiceDto>> GetServicesByTenantAsync(Guid tenantId) =>
        _context.EmployeeServices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(service =>
                service.TenantId == tenantId &&
                service.IsActive &&
                service.IsApprovedByManager)
            .OrderBy(service => service.ServiceName)
            .Select(service => new PublicServiceDto
            {
                Id = service.Id,
                ServiceName = service.ServiceName,
                DurationInMinutes = service.DurationInMinutes,
                Price = service.Price
            })
            .ToListAsync();
}
