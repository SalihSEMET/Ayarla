using System.Data;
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
    private readonly TimeProvider _timeProvider;

    public EmployeeScheduleManager(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task<Guid> AddScheduleAsync(CreateEmployeeScheduleDto request)
    {
        var tenantId = GetRequiredTenantId();
        ValidateRequest(request);
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        await EmployeeBookingLock.AcquireAsync(_context, tenantId, request.EmployeeId);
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
        await transaction.CommitAsync();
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
        var tenantId = GetRequiredTenantId();
        ValidateRequest(request);
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var employeeId = await GetScheduleEmployeeIdAsync(id);
        if (employeeId != request.EmployeeId)
        {
            throw new ConflictException("A schedule cannot be transferred to another employee.");
        }

        await EmployeeBookingLock.AcquireAsync(_context, tenantId, employeeId);
        var schedule = await GetScheduleAsync(id);
        await _context.Entry(schedule).ReloadAsync();
        if (!schedule.IsActive) throw new ConflictException("The schedule changed. Reload it before editing.");
        await ProtectAppointmentsAsync(schedule, request);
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
            request.Notes,
            _timeProvider.GetUtcNow().UtcDateTime));
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task DeleteScheduleAsync(Guid id)
    {
        var tenantId = GetRequiredTenantId();
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var employeeId = await GetScheduleEmployeeIdAsync(id);
        await EmployeeBookingLock.AcquireAsync(_context, tenantId, employeeId);
        var schedule = await GetScheduleAsync(id);
        await _context.Entry(schedule).ReloadAsync();
        if (!schedule.IsActive) throw new ConflictException("The schedule changed. Reload it before deleting.");
        await ProtectAppointmentsAsync(schedule, null);
        schedule.IsActive = false;
        schedule.UpdatedAt = _timeProvider.GetUtcNow().UtcDateTime;
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private async Task ProtectAppointmentsAsync(EmployeeSchedule existing, CreateEmployeeScheduleDto? replacement)
    {
        var zoneId = await _context.Businesses.Where(x => x.TenantId == existing.TenantId).Select(x => x.TimeZoneId).SingleAsync();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var start = BusinessOperationsManager.LocalUtc(existing.WorkDate, TimeOnly.MinValue, zone);
        var end = BusinessOperationsManager.LocalUtc(existing.WorkDate.AddDays(1), TimeOnly.MinValue, zone);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var bookings = await _context.Appointments.AsNoTracking().WhereActiveLifecycle().Where(x => x.EmployeeId == existing.EmployeeId &&
            x.StartAtUtc < end && x.ReservedUntilUtc > start && x.ReservedUntilUtc > now).ToListAsync();
        if (bookings.Count == 0) return;
        var schedules = await _context.EmployeeSchedules.AsNoTracking().Where(x => x.EmployeeId == existing.EmployeeId &&
            x.WorkDate == existing.WorkDate && x.Id != existing.Id).ToListAsync();
        if (replacement is not null && replacement.WorkDate == existing.WorkDate)
            schedules.Add(EmployeeSchedule.Create(existing.TenantId, existing.EmployeeId, replacement.WorkDate, replacement.StartsAt, replacement.EndsAt));
        var ranges = schedules.OrderBy(x => x.StartsAt).Select(x => (Start: BusinessOperationsManager.LocalUtc(x.WorkDate, x.StartsAt, zone),
            End: BusinessOperationsManager.LocalUtc(x.WorkDate, x.EndsAt, zone))).ToList();
        var merged = new List<(DateTime Start, DateTime End)>();
        foreach (var range in ranges)
            if (merged.Count > 0 && range.Start <= merged[^1].End) merged[^1] = (merged[^1].Start, range.End > merged[^1].End ? range.End : merged[^1].End);
            else merged.Add(range);
        if (bookings.Any(x => !merged.Any(r => r.Start <= x.StartAtUtc && r.End >= x.ReservedUntilUtc)))
            throw new ConflictException("This change would uncover an active appointment. Move or cancel it explicitly first.");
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

    private async Task<EmployeeSchedule> GetScheduleAsync(Guid id) =>
        await _context.EmployeeSchedules.SingleOrDefaultAsync(schedule => schedule.Id == id)
        ?? throw new ResourceNotFoundException("Employee schedule not found.");

    private async Task<Guid> GetScheduleEmployeeIdAsync(Guid id) =>
        await _context.EmployeeSchedules
            .AsNoTracking()
            .Where(schedule => schedule.Id == id)
            .Select(schedule => (Guid?)schedule.EmployeeId)
            .SingleOrDefaultAsync()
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
