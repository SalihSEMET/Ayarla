using Ayarla.Application.DTOs.Employee;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class EmployeeService : IEmployeeService
{
    private readonly AppDbContext _context;

    public EmployeeService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Guid> CreateEmployeeAsync(CreateEmployeeDto request)
    {
        var tenantId = GetRequiredTenantId();
        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var emailExists = await _context.Employees.AnyAsync(employee =>
            employee.Email.ToUpper() == normalizedEmail);
        if (emailExists)
        {
            throw new InvalidOperationException("An employee with this email already exists in the tenant.");
        }

        var employee = new Employee
        {
            TenantId = tenantId,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Title = request.Title.Trim(),
            Email = request.Email.Trim()
        };

        _context.Employees.Add(employee);
        await _context.SaveChangesAsync();
        return employee.Id;
    }

    public async Task<List<EmployeeDto>> GetAllEmployeesAsync() =>
        await _context.Employees
            .AsNoTracking()
            .OrderBy(employee => employee.FirstName)
            .ThenBy(employee => employee.LastName)
            .Select(employee => ToDto(employee))
            .ToListAsync();

    public async Task<EmployeeDto> GetEmployeeByIdAsync(Guid id)
    {
        var employee = await _context.Employees
            .AsNoTracking()
            .SingleOrDefaultAsync(employee => employee.Id == id)
            ?? throw new KeyNotFoundException("Employee not found.");

        return ToDto(employee);
    }

    public async Task UpdateEmployeeAsync(Guid id, CreateEmployeeDto request)
    {
        var employee = await GetEmployeeAsync(id);
        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var emailExists = await _context.Employees.AnyAsync(candidate =>
            candidate.Id != id && candidate.Email.ToUpper() == normalizedEmail);
        if (emailExists)
        {
            throw new InvalidOperationException("An employee with this email already exists in the tenant.");
        }

        employee.FirstName = request.FirstName.Trim();
        employee.LastName = request.LastName.Trim();
        employee.Title = request.Title.Trim();
        employee.Email = request.Email.Trim();
        employee.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }

    public async Task DeleteEmployeeAsync(Guid id)
    {
        var employee = await GetEmployeeAsync(id);
        employee.IsActive = false;
        employee.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }

    private async Task<Employee> GetEmployeeAsync(Guid id) =>
        await _context.Employees.SingleOrDefaultAsync(employee => employee.Id == id)
        ?? throw new KeyNotFoundException("Employee not found.");

    private Guid GetRequiredTenantId() =>
        _context.TenantId ?? throw new UnauthorizedAccessException(
            "A tenant context is required for this operation.");

    private static EmployeeDto ToDto(Employee employee) => new()
    {
        Id = employee.Id,
        FirstName = employee.FirstName,
        LastName = employee.LastName,
        Title = employee.Title,
        Email = employee.Email,
        IsActive = employee.IsActive,
        CreatedAt = employee.CreatedAt
    };
}
