using Ayarla.Application.DTOs.EmployeeSchedule;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class EmployeeScheduleManager : IEmployeeScheduleManager
{
    private readonly AppDbContext _context;

    public EmployeeScheduleManager(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Guid> AddScheduleAsync(CreateEmployeeScheduleDto request)
    {
        var tenantId = GetRequiredTenantId();
        ValidateRequest(request);
        await EnsureEmployeeExistsAsync(request.EmployeeId);
        await EnsureScheduleDoesNotOverlapAsync(
            request.EmployeeId,
            request.WorkDate,
            request.StartsAt,
            request.EndsAt);

        var schedule = ExecuteValidated(() => EmployeeSchedule.Create(
            tenantId,
            request.EmployeeId,
            request.WorkDate,
            request.StartsAt,
            request.EndsAt,
            request.Notes));
        _context.EmployeeSchedules.Add(schedule);
        await _context.SaveChangesAsync();
        return schedule.Id;
    }

    public Task<List<EmployeeScheduleDto>> GetSchedulesByEmployeeIdAsync(Guid employeeId) =>
        _context.EmployeeSchedules
            .AsNoTracking()
            .Where(schedule => schedule.EmployeeId == employeeId)
            .OrderBy(schedule => schedule.WorkDate)
            .ThenBy(schedule => schedule.StartsAt)
            .Select(schedule => new EmployeeScheduleDto
            {
                Id = schedule.Id,
                EmployeeId = schedule.EmployeeId,
                WorkDate = schedule.WorkDate,
                StartsAt = schedule.StartsAt,
                EndsAt = schedule.EndsAt,
                Notes = schedule.Notes
            })
            .ToListAsync();

    public async Task UpdateScheduleAsync(Guid id, CreateEmployeeScheduleDto request)
    {
        ValidateRequest(request);
        var schedule = await GetScheduleAsync(id);
        if (schedule.EmployeeId != request.EmployeeId)
        {
            throw new ConflictException("A schedule cannot be transferred to another employee.");
        }

        await EnsureScheduleDoesNotOverlapAsync(
            request.EmployeeId,
            request.WorkDate,
            request.StartsAt,
            request.EndsAt,
            id);
        ExecuteValidated(() => schedule.Update(
            request.WorkDate,
            request.StartsAt,
            request.EndsAt,
            request.Notes));
        await _context.SaveChangesAsync();
    }

    public async Task DeleteScheduleAsync(Guid id)
    {
        var schedule = await GetScheduleAsync(id);
        schedule.IsActive = false;
        schedule.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }

    private async Task EnsureScheduleDoesNotOverlapAsync(
        Guid employeeId,
        DateOnly workDate,
        TimeOnly startsAt,
        TimeOnly endsAt,
        Guid? excludedScheduleId = null)
    {
        var overlaps = await _context.EmployeeSchedules.AnyAsync(schedule =>
            schedule.EmployeeId == employeeId &&
            schedule.WorkDate == workDate &&
            schedule.Id != excludedScheduleId &&
            startsAt < schedule.EndsAt &&
            endsAt > schedule.StartsAt);
        if (overlaps)
        {
            throw new ConflictException("The employee already has an overlapping schedule window.");
        }
    }

    private async Task EnsureEmployeeExistsAsync(Guid employeeId)
    {
        if (!await _context.Employees.AnyAsync(employee => employee.Id == employeeId))
        {
            throw new ResourceNotFoundException("Employee not found.");
        }
    }

    private async Task<EmployeeSchedule> GetScheduleAsync(Guid id) =>
        await _context.EmployeeSchedules.SingleOrDefaultAsync(schedule => schedule.Id == id)
        ?? throw new ResourceNotFoundException("Employee schedule not found.");

    private Guid GetRequiredTenantId() =>
        _context.TenantId ?? throw new ForbiddenException(
            "A tenant context is required for this operation.");

    private static void ValidateRequest(CreateEmployeeScheduleDto request)
    {
        if (request.EmployeeId == Guid.Empty)
        {
            throw new RequestValidationException("Employee ID is required.");
        }

        if (request.EndsAt <= request.StartsAt)
        {
            throw new RequestValidationException(
                "Schedule end time must be after its start time.");
        }
    }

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
