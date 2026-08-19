using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using ServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Services;

public sealed class EmployeeServiceManager : IEmployeeServiceManager
{
    private readonly AppDbContext _context;

    public EmployeeServiceManager(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Guid> AddServiceAsync(CreateEmployeeServiceDto request)
    {
        var tenantId = GetRequiredTenantId();
        var employeeExists = await _context.Employees.AnyAsync(employee => employee.Id == request.EmployeeId);
        if (!employeeExists)
        {
            throw new KeyNotFoundException("Employee not found.");
        }

        var service = new ServiceEntity
        {
            TenantId = tenantId,
            EmployeeId = request.EmployeeId,
            ServiceName = request.ServiceName.Trim(),
            DurationInMinutes = request.DuractionInMinutes,
            Price = request.Price,
            IsApprovedByManager = true
        };

        _context.EmployeeServices.Add(service);
        await _context.SaveChangesAsync();
        return service.Id;
    }

    public async Task<List<EmployeeServiceDto>> GetServicesByEmployeeIdAsync(Guid employeeId) =>
        await _context.EmployeeServices
            .AsNoTracking()
            .Where(service => service.EmployeeId == employeeId)
            .OrderBy(service => service.ServiceName)
            .Select(service => ToDto(service))
            .ToListAsync();

    public async Task UpdateServiceAsync(Guid id, CreateEmployeeServiceDto request)
    {
        var service = await GetServiceAsync(id);
        var employeeExists = await _context.Employees.AnyAsync(employee => employee.Id == request.EmployeeId);
        if (!employeeExists)
        {
            throw new KeyNotFoundException("Employee not found.");
        }

        service.EmployeeId = request.EmployeeId;
        service.ServiceName = request.ServiceName.Trim();
        service.DurationInMinutes = request.DuractionInMinutes;
        service.Price = request.Price;
        service.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }

    public async Task DeleteServiceAsync(Guid id)
    {
        var service = await GetServiceAsync(id);
        service.IsActive = false;
        service.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }

    private async Task<ServiceEntity> GetServiceAsync(Guid id) =>
        await _context.EmployeeServices.SingleOrDefaultAsync(service => service.Id == id)
        ?? throw new KeyNotFoundException("Service not found.");

    private Guid GetRequiredTenantId() =>
        _context.TenantId ?? throw new UnauthorizedAccessException(
            "A tenant context is required for this operation.");

    private static EmployeeServiceDto ToDto(ServiceEntity service) => new()
    {
        Id = service.Id,
        EmployeeId = service.EmployeeId,
        ServiceName = service.ServiceName,
        DurationInMinutes = service.DurationInMinutes,
        Price = service.Price,
        IsApprovedByManager = service.IsApprovedByManager,
        IsActive = service.IsActive
    };
}
