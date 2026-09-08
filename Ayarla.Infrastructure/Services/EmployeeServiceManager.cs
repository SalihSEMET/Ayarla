using System.Data;
using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using ServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Services;

public sealed class EmployeeServiceManager : IEmployeeServiceManager
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public EmployeeServiceManager(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task<Guid> AddServiceAsync(CreateEmployeeServiceDto request)
    {
        var tenantId = GetRequiredTenantId();
        if (request.EmployeeId == Guid.Empty)
        {
            throw new RequestValidationException("Employee ID is required.");
        }

        await EnsureEmployeeExistsAsync(request.EmployeeId);
        var service = ExecuteValidated(() => ServiceEntity.CreateApproved(
            tenantId,
            request.EmployeeId,
            request.ServiceName,
            request.DurationInMinutes,
            request.BufferInMinutes,
            request.Price));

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
            throw new ForbiddenException("An active employee profile is required.");
        }

        var service = ExecuteValidated(() => ServiceEntity.Propose(
            tenantId,
            employeeId,
            request.ServiceName,
            request.ProposedDurationInMinutes,
            request.ProposedBufferInMinutes));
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
            throw new ConflictException("A service cannot be transferred to another employee.");
        }

        ExecuteValidated(() =>
        {
            service.UpdateProposal(
                request.ServiceName,
                request.DurationInMinutes,
                request.BufferInMinutes);
            service.Approve(request.DurationInMinutes, request.BufferInMinutes, request.Price);
        });
        await _context.SaveChangesAsync();
    }

    public async Task ApproveServiceAsync(Guid id, ApproveEmployeeServiceDto request)
    {
        var service = await GetServiceAsync(id);
        ExecuteValidated(() => service.Approve(
            request.DurationInMinutes,
            request.BufferInMinutes,
            request.Price));
        await _context.SaveChangesAsync();
    }

    public async Task RejectServiceAsync(Guid id, RejectEmployeeServiceDto request)
    {
        var tenantId = GetRequiredTenantId();
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var employeeId = await GetServiceEmployeeIdAsync(id);
        await EmployeeBookingLock.AcquireAsync(_context, tenantId, employeeId);
        var service = await GetServiceAsync(id);
        ExecuteValidated(() => service.Reject(request.Reason));
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task DeleteServiceAsync(Guid id)
    {
        var tenantId = GetRequiredTenantId();
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var employeeId = await GetServiceEmployeeIdAsync(id);
        await EmployeeBookingLock.AcquireAsync(_context, tenantId, employeeId);

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var hasProtectedAppointment = await _context.Appointments
            .IgnoreQueryFilters()
            .WhereProtectedFromDeactivation(nowUtc)
            .AnyAsync(appointment =>
                appointment.TenantId == tenantId &&
                appointment.EmployeeServiceId == id);
        if (hasProtectedAppointment)
        {
            throw new ConflictException(
                "Resolve current or future active appointments before deactivating this service.");
        }

        var service = await GetServiceAsync(id);
        service.IsActive = false;
        service.UpdatedAt = nowUtc;
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private async Task<ServiceEntity> GetServiceAsync(Guid id) =>
        await _context.EmployeeServices.SingleOrDefaultAsync(service => service.Id == id)
        ?? throw new ResourceNotFoundException("Service not found.");

    private async Task<Guid> GetServiceEmployeeIdAsync(Guid id) =>
        await _context.EmployeeServices
            .AsNoTracking()
            .Where(service => service.Id == id)
            .Select(service => (Guid?)service.EmployeeId)
            .SingleOrDefaultAsync()
        ?? throw new ResourceNotFoundException("Service not found.");

    private async Task EnsureEmployeeExistsAsync(Guid employeeId)
    {
        if (!await _context.Employees.AnyAsync(employee => employee.Id == employeeId))
        {
            throw new ResourceNotFoundException("Employee not found.");
        }
    }

    private Guid GetRequiredTenantId() =>
        _context.TenantId ?? throw new ForbiddenException(
            "A tenant context is required for this operation.");

    private static T ExecuteValidated<T>(Func<T> operation)
    {
        try
        {
            return operation();
        }
        catch (ArgumentException exception)
        {
            throw new RequestValidationException(exception.Message);
        }
    }

    private static void ExecuteValidated(Action operation)
    {
        try
        {
            operation();
        }
        catch (ArgumentException exception)
        {
            throw new RequestValidationException(exception.Message);
        }
    }
}
