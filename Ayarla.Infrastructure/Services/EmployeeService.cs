using System.Data;
using Ayarla.Application.DTOs.Employee;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class EmployeeService : IEmployeeService
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public EmployeeService(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task<Guid> CreateEmployeeAsync(CreateEmployeeDto request)
    {
        var tenantId = GetRequiredTenantId();
        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var user = await _context.Users.SingleOrDefaultAsync(candidate =>
            candidate.NormalizedEmail == normalizedEmail)
            ?? throw new ResourceNotFoundException(
                "The employee must register an Ayarla account before being added to a business.");

        var existingProfile = await _context.Employees
            .IgnoreQueryFilters()
            .AnyAsync(employee => employee.TenantId == tenantId && employee.UserId == user.Id);
        if (existingProfile)
        {
            throw new ConflictException("This user is already an employee of the tenant.");
        }

        var employee = ExecuteValidated(() => Employee.Create(tenantId, user.Id, request.Title));
        var employeeRole = UserRoleAssignment.Create(user.Id, UserRole.Employee, tenantId);
        _context.Employees.Add(employee);
        _context.UserRoleAssignments.Add(employeeRole);
        await _context.SaveChangesAsync();
        return employee.Id;
    }

    public Task<List<EmployeeDto>> GetAllEmployeesAsync() =>
        _context.Employees
            .AsNoTracking()
            .OrderBy(employee => employee.User.FirstName)
            .ThenBy(employee => employee.User.LastName)
            .Select(employee => new EmployeeDto
            {
                Id = employee.Id,
                UserId = employee.UserId,
                TimeZoneId = _context.Businesses.Where(business => business.TenantId == employee.TenantId)
                    .Select(business => business.TimeZoneId).First(),
                FirstName = employee.User.FirstName,
                LastName = employee.User.LastName,
                Title = employee.Title,
                Email = employee.User.Email,
                IsActive = employee.IsActive,
                CreatedAt = employee.CreatedAt
            })
            .ToListAsync();

    public async Task<EmployeeDto> GetEmployeeByIdAsync(Guid id)
    {
        var employee = await _context.Employees
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new EmployeeDto
            {
                Id = item.Id,
                UserId = item.UserId,
                TimeZoneId = _context.Businesses.Where(business => business.TenantId == item.TenantId)
                    .Select(business => business.TimeZoneId).First(),
                FirstName = item.User.FirstName,
                LastName = item.User.LastName,
                Title = item.Title,
                Email = item.User.Email,
                IsActive = item.IsActive,
                CreatedAt = item.CreatedAt
            })
            .SingleOrDefaultAsync()
            ?? throw new ResourceNotFoundException("Employee not found.");

        return employee;
    }

    public async Task UpdateEmployeeAsync(Guid id, CreateEmployeeDto request)
    {
        var employee = await GetEmployeeAsync(id);
        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var currentEmail = await _context.Users
            .Where(user => user.Id == employee.UserId)
            .Select(user => user.NormalizedEmail)
            .SingleAsync();
        if (!string.Equals(currentEmail, normalizedEmail, StringComparison.Ordinal))
        {
            throw new ConflictException("An employee profile cannot be transferred to another user.");
        }

        ExecuteValidated(() => employee.UpdateTitle(request.Title));
        await _context.SaveChangesAsync();
    }

    public async Task DeleteEmployeeAsync(Guid id)
    {
        var tenantId = GetRequiredTenantId();
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        await EmployeeBookingLock.AcquireAsync(_context, tenantId, id);

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var hasProtectedAppointment = await _context.Appointments
            .IgnoreQueryFilters()
            .WhereProtectedFromDeactivation(nowUtc)
            .AnyAsync(appointment =>
                appointment.TenantId == tenantId &&
                appointment.EmployeeId == id);
        if (hasProtectedAppointment)
        {
            throw new ConflictException(
                "Resolve current or future active appointments before deactivating this employee.");
        }

        var employee = await GetEmployeeAsync(id);
        employee.IsActive = false;
        employee.UpdatedAt = nowUtc;

        var role = await _context.UserRoleAssignments.SingleOrDefaultAsync(assignment =>
            assignment.UserId == employee.UserId &&
            assignment.TenantId == employee.TenantId &&
            assignment.Role == UserRole.Employee);
        if (role is not null)
        {
            role.IsActive = false;
            role.UpdatedAt = nowUtc;
        }

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private async Task<Employee> GetEmployeeAsync(Guid id) =>
        await _context.Employees.SingleOrDefaultAsync(employee => employee.Id == id)
        ?? throw new ResourceNotFoundException("Employee not found.");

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
