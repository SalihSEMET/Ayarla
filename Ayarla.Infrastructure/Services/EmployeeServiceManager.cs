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
        await EnsureEmployeeExistsAsync(request.EmployeeId);
        var service = ServiceEntity.CreateApproved(
            tenantId,
            request.EmployeeId,
            request.ServiceName,
            request.DurationInMinutes,
            request.BufferInMinutes,
            request.Price);

        _context.EmployeeServices.Add(service);
        await _context.SaveChangesAsync();
        return service.Id;
    }

    public async Task<Guid> ProposeServiceAsync(Guid userId, ProposeEmployeeServiceDto request)
    {
        var tenantId = GetRequiredTenantId();
        var employeeId = await _context.Employees
            .Where(employee => employee.UserId == userId)
            .Select(employee => employee.Id)
            .SingleOrDefaultAsync();
        if (employeeId == Guid.Empty)
        {
            throw new UnauthorizedAccessException("An active employee profile is required.");
        }

        var service = ServiceEntity.Propose(
            tenantId,
            employeeId,
            request.ServiceName,
            request.ProposedDurationInMinutes,
            request.ProposedBufferInMinutes);
        _context.EmployeeServices.Add(service);
        await _context.SaveChangesAsync();
        return service.Id;
    }

    public Task<List<EmployeeServiceDto>> GetServicesByEmployeeIdAsync(Guid employeeId) =>
        _context.EmployeeServices
            .AsNoTracking()
            .Where(service => service.EmployeeId == employeeId)
            .OrderBy(service => service.ServiceName)
            .Select(service => new EmployeeServiceDto
            {
                Id = service.Id,
                EmployeeId = service.EmployeeId,
                ServiceName = service.ServiceName,
                ProposedDurationInMinutes = service.ProposedDurationInMinutes,
                ProposedBufferInMinutes = service.ProposedBufferInMinutes,
                DurationInMinutes = service.DurationInMinutes,
                BufferInMinutes = service.BufferInMinutes,
                Price = service.Price,
                ApprovalStatus = service.ApprovalStatus,
                RejectionReason = service.RejectionReason,
                IsActive = service.IsActive
            })
            .ToListAsync();

    public async Task UpdateServiceAsync(Guid id, CreateEmployeeServiceDto request)
    {
        var service = await GetServiceAsync(id);
        if (service.EmployeeId != request.EmployeeId)
        {
            throw new InvalidOperationException("A service cannot be transferred to another employee.");
        }

        service.UpdateProposal(
            request.ServiceName,
            request.DurationInMinutes,
            request.BufferInMinutes);
        service.Approve(request.DurationInMinutes, request.BufferInMinutes, request.Price);
        await _context.SaveChangesAsync();
    }

    public async Task ApproveServiceAsync(Guid id, ApproveEmployeeServiceDto request)
    {
        var service = await GetServiceAsync(id);
        service.Approve(request.DurationInMinutes, request.BufferInMinutes, request.Price);
        await _context.SaveChangesAsync();
    }

    public async Task RejectServiceAsync(Guid id, RejectEmployeeServiceDto request)
    {
        var service = await GetServiceAsync(id);
        service.Reject(request.Reason);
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

    private async Task EnsureEmployeeExistsAsync(Guid employeeId)
    {
        if (!await _context.Employees.AnyAsync(employee => employee.Id == employeeId))
        {
            throw new KeyNotFoundException("Employee not found.");
        }
    }

    private Guid GetRequiredTenantId() =>
        _context.TenantId ?? throw new UnauthorizedAccessException(
            "A tenant context is required for this operation.");
}
