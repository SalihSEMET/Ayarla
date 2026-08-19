using Ayarla.Application.DTOs.EmployeeShift;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class EmployeeShiftManager : IEmployeeShiftManager
{
    private readonly AppDbContext _context;

    public EmployeeShiftManager(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Guid> AddShiftAsync(CreateEmployeeShiftDto request)
    {
        var tenantId = GetRequiredTenantId();
        ValidateShift(request);
        if (!await _context.Employees.AnyAsync(employee => employee.Id == request.EmployeeId))
        {
            throw new KeyNotFoundException("Employee not found.");
        }

        var shift = new EmployeeShiftLog
        {
            TenantId = tenantId,
            EmployeeId = request.EmployeeId,
            ShiftDate = request.ShiftDate.Date,
            StartTime = request.StartTime,
            EndTime = request.EndTime,
            Notes = request.Notes?.Trim()
        };

        _context.EmployeeShiftLogs.Add(shift);
        await _context.SaveChangesAsync();
        return shift.Id;
    }

    public async Task<List<EmployeeShiftDto>> GetShiftsByEmployeeIdAsync(Guid employeeId) =>
        await _context.EmployeeShiftLogs
            .AsNoTracking()
            .Where(shift => shift.EmployeeId == employeeId)
            .OrderBy(shift => shift.ShiftDate)
            .ThenBy(shift => shift.StartTime)
            .Select(shift => ToDto(shift))
            .ToListAsync();

    public async Task UpdateShiftAsync(Guid id, CreateEmployeeShiftDto request)
    {
        ValidateShift(request);
        var shift = await GetShiftAsync(id);
        if (!await _context.Employees.AnyAsync(employee => employee.Id == request.EmployeeId))
        {
            throw new KeyNotFoundException("Employee not found.");
        }

        shift.EmployeeId = request.EmployeeId;
        shift.ShiftDate = request.ShiftDate.Date;
        shift.StartTime = request.StartTime;
        shift.EndTime = request.EndTime;
        shift.Notes = request.Notes?.Trim();
        shift.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }

    public async Task DeleteShiftAsync(Guid id)
    {
        var shift = await GetShiftAsync(id);
        shift.IsActive = false;
        shift.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }

    private async Task<EmployeeShiftLog> GetShiftAsync(Guid id) =>
        await _context.EmployeeShiftLogs.SingleOrDefaultAsync(shift => shift.Id == id)
        ?? throw new KeyNotFoundException("Shift not found.");

    private Guid GetRequiredTenantId() =>
        _context.TenantId ?? throw new UnauthorizedAccessException(
            "A tenant context is required for this operation.");

    private static void ValidateShift(CreateEmployeeShiftDto request)
    {
        if (request.EndTime <= request.StartTime)
        {
            throw new ArgumentException("Shift end time must be after its start time.");
        }
    }

    private static EmployeeShiftDto ToDto(EmployeeShiftLog shift) => new()
    {
        Id = shift.Id,
        EmployeeId = shift.EmployeeId,
        ShiftDate = shift.ShiftDate,
        StartTime = shift.StartTime,
        EndTime = shift.EndTime,
        Notes = shift.Notes
    };
}
