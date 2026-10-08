using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class BusinessOperationsManager(AppDbContext db, TimeProvider clock) : IBusinessOperationsManager
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    public Task<StaffOperationsAccessDto> GetAccessAsync(Guid actor, CancellationToken ct) =>
        BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.None, ct);

    public async Task<IReadOnlyList<OperationsEmployeeDto>> GetEmployeesAsync(Guid actor, CancellationToken ct)
    {
        var access = await GetAccessAsync(actor, ct);
        if (!access.IsOwner && (access.Permissions & (BusinessPermission.ViewCalendar | BusinessPermission.ManageSchedules)) == 0)
            throw new ForbiddenException("Calendar or scheduling access is required.");
        return await db.Employees.AsNoTracking().OrderBy(x => x.User.FirstName)
            .Select(x => new OperationsEmployeeDto(x.Id, x.User.FirstName + " " + x.User.LastName)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ScheduleTemplateDto>> GetTemplatesAsync(Guid actor, Guid employeeId, CancellationToken ct)
    {
        await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ManageSchedules, ct);
        var rows = await db.WeeklyScheduleTemplates.AsNoTracking().Include(x => x.Days)
            .Where(x => x.EmployeeId == employeeId).OrderBy(x => x.Name).ToListAsync(ct);
        return rows.Select(x => new ScheduleTemplateDto(x.Id, x.EmployeeId, x.Name,
            x.Days.OrderBy(d => d.DayOfWeek).ThenBy(d => d.StartsAt).Select(d => new WeeklyDayDto(d.DayOfWeek, d.StartsAt, d.EndsAt)).ToArray())).ToArray();
    }

    public async Task<IReadOnlyList<OperationsServiceDto>> GetServicesAsync(Guid actor, Guid employeeId, CancellationToken ct)
    {
        await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ManageCalendar, ct);
        return await db.EmployeeServices.AsNoTracking().Where(x => x.EmployeeId == employeeId &&
            x.Employee.IsActive && x.ApprovalStatus == ServiceApprovalStatus.Approved && x.DurationInMinutes != null)
            .OrderBy(x => x.ServiceName).Select(x => new OperationsServiceDto(x.Id, x.ServiceName, x.DurationInMinutes!.Value)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<DatedScheduleDto>> GetSchedulesAsync(Guid actor, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ManageSchedules, ct);
        if (to < from || to.DayNumber - from.DayNumber > 90) throw new RequestValidationException("Select at most 91 days.");
        return await db.EmployeeSchedules.AsNoTracking().Where(x => x.EmployeeId == employeeId && x.WorkDate >= from && x.WorkDate <= to)
            .OrderBy(x => x.WorkDate).ThenBy(x => x.StartsAt).Select(x => new DatedScheduleDto(x.WorkDate, x.StartsAt, x.EndsAt)).ToListAsync(ct);
    }

    public async Task<OperationsFinanceDto> GetFinanceAsync(Guid actor, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var access = await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ViewFinance, ct);
        if (from.Year < 2000 || to.Year > 9997 || to < from || to.DayNumber - from.DayNumber > 365)
            throw new RequestValidationException("Select at most 366 days.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(access.TimeZoneId);
        var start = LocalUtc(from, TimeOnly.MinValue, zone); var end = LocalUtc(to.AddDays(1), TimeOnly.MinValue, zone);
        var rows = db.Appointments.AsNoTracking().Where(x => x.StartAtUtc >= start && x.StartAtUtc < end);
        var summary = await rows.GroupBy(x => 1).Select(g => new OperationsFinanceDto(g.Count(),
            g.Count(x => x.Status == AppointmentStatus.Completed),
            g.Sum(x => x.Status == AppointmentStatus.Completed ? x.TotalPrice : 0))).SingleOrDefaultAsync(ct);
        return summary ?? new OperationsFinanceDto(0, 0, 0);
    }

    public async Task<Guid> SaveTemplateAsync(Guid actor, SaveScheduleTemplateDto request, CancellationToken ct)
    {
        if (request.Days is null || request.Days.Count is < 1 or > 21 || string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length is < 2 or > 100)
            throw new RequestValidationException("A name and 1-21 weekly windows are required.");
        foreach (var day in request.Days)
            if (day.DayOfWeek is < 0 or > 6 || day.StartsAt >= day.EndsAt)
                throw new RequestValidationException("Invalid weekly window.");
        foreach (var group in request.Days.GroupBy(x => x.DayOfWeek)) ValidateWindows(group.Select(x => (x.StartsAt, x.EndsAt)));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var access = await LockAsync(actor, request.EmployeeId, ct);
        var template = new WeeklyScheduleTemplate { TenantId = access.TenantId, EmployeeId = request.EmployeeId, Name = request.Name.Trim() };
        template.Days = request.Days.Select(x => new WeeklyScheduleDay { TenantId = access.TenantId,
            TemplateId = template.Id, DayOfWeek = x.DayOfWeek, StartsAt = x.StartsAt, EndsAt = x.EndsAt }).ToList();
        db.WeeklyScheduleTemplates.Add(template);
        Audit(actor, access.TenantId, template.Id, "schedule-template-created", "Weekly schedule template saved.");
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return template.Id;
    }

    public async Task<int> ApplyTemplateAsync(Guid actor, ApplyScheduleTemplateDto request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ManageSchedules, ct);
        var template = await db.WeeklyScheduleTemplates.AsNoTracking().Include(x => x.Days)
            .SingleOrDefaultAsync(x => x.Id == request.TemplateId, ct) ?? throw new ResourceNotFoundException("Template not found.");
        var access = await LockAsync(actor, template.EmployeeId, ct);
        ValidateRange(request.FromDate, request.ToDate, access.TimeZoneId);
        var windows = new List<DatedScheduleDto>();
        for (var date = request.FromDate; date <= request.ToDate; date = date.AddDays(1))
            windows.AddRange(template.Days.Where(x => x.DayOfWeek == (int)date.DayOfWeek).Select(x => new DatedScheduleDto(date, x.StartsAt, x.EndsAt)));
        if (windows.Count == 0) throw new RequestValidationException("The selected range contains no template days.");
        await ApplyUnderLockAsync(actor, access, template.EmployeeId, request.FromDate, request.ToDate, windows, request.ReplaceExisting, ct);
        await tx.CommitAsync(ct); return windows.Count;
    }

    public async Task<int> CopyWeekAsync(Guid actor, CopyScheduleWeekDto request, CancellationToken ct)
    {
        if (request.SourceWeek.DayOfWeek != DayOfWeek.Monday || request.TargetWeek.DayOfWeek != DayOfWeek.Monday ||
            request.SourceWeek == request.TargetWeek || request.SourceWeek.Year is < 2000 or > 9997 || request.TargetWeek.Year is < 2000 or > 9997)
            throw new RequestValidationException("Select two different Monday-starting weeks.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var access = await LockAsync(actor, request.EmployeeId, ct);
        ValidateRange(request.TargetWeek, request.TargetWeek.AddDays(6), access.TimeZoneId);
        var sourceEnd = request.SourceWeek.AddDays(6);
        var source = await db.EmployeeSchedules.AsNoTracking().Where(x => x.EmployeeId == request.EmployeeId &&
            x.WorkDate >= request.SourceWeek && x.WorkDate <= sourceEnd).ToListAsync(ct);
        if (source.Count == 0 || source.Count > 500) throw new ConflictException("The source week must contain 1-500 schedule windows.");
        var windows = source.Select(x => new DatedScheduleDto(request.TargetWeek.AddDays(x.WorkDate.DayNumber - request.SourceWeek.DayNumber), x.StartsAt, x.EndsAt)).ToList();
        await ApplyUnderLockAsync(actor, access, request.EmployeeId, request.TargetWeek, request.TargetWeek.AddDays(6), windows, request.ReplaceExisting, ct);
        await tx.CommitAsync(ct); return windows.Count;
    }

    public async Task<int> ReplaceSchedulesAsync(Guid actor, BulkScheduleDto request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var access = await LockAsync(actor, request.EmployeeId, ct);
        ValidateRange(request.FromDate, request.ToDate, access.TimeZoneId);
        if (request.Windows is null || request.Windows.Count > 500 || request.Windows.Any(x => x.Date < request.FromDate || x.Date > request.ToDate))
            throw new RequestValidationException("Bulk windows must fit the selected range (maximum 500).");
        await ApplyUnderLockAsync(actor, access, request.EmployeeId, request.FromDate, request.ToDate, request.Windows, true, ct);
        await tx.CommitAsync(ct); return request.Windows.Count;
    }

    private async Task ApplyUnderLockAsync(Guid actor, StaffOperationsAccessDto access, Guid employee, DateOnly from, DateOnly to,
        List<DatedScheduleDto> windows, bool replace, CancellationToken ct)
    {
        foreach (var group in windows.GroupBy(x => x.Date)) ValidateWindows(group.Select(x => (x.StartsAt, x.EndsAt)));
        var existing = await db.EmployeeSchedules.Where(x => x.EmployeeId == employee && x.WorkDate >= from && x.WorkDate <= to).ToListAsync(ct);
        foreach (var row in existing) await db.Entry(row).ReloadAsync(ct);
        existing = existing.Where(x => x.IsActive).ToList();
        if (!replace && existing.Any(x => windows.Any(w => w.Date == x.WorkDate && w.StartsAt < x.EndsAt && w.EndsAt > x.StartsAt)))
            throw new ConflictException("Existing schedule windows overlap. Choose explicit replacement or another range.");
        if (replace)
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(access.TimeZoneId);
            var start = LocalUtc(from, TimeOnly.MinValue, zone); var end = LocalUtc(to.AddDays(1), TimeOnly.MinValue, zone);
            var appointments = await db.Appointments.AsNoTracking().WhereActiveLifecycle()
                .Where(x => x.EmployeeId == employee && x.StartAtUtc < end && x.ReservedUntilUtc > start && x.ReservedUntilUtc > Now).ToListAsync(ct);
            var intervals = windows.Select(x => (Start: LocalUtc(x.Date, x.StartsAt, zone), End: LocalUtc(x.Date, x.EndsAt, zone))).OrderBy(x => x.Start).ToList();
            var merged = new List<(DateTime Start, DateTime End)>();
            foreach (var interval in intervals)
                if (merged.Count > 0 && interval.Start <= merged[^1].End) merged[^1] = (merged[^1].Start, interval.End > merged[^1].End ? interval.End : merged[^1].End);
                else merged.Add(interval);
            if (appointments.Any(a => !merged.Any(w => w.Start <= a.StartAtUtc && w.End >= a.ReservedUntilUtc)))
                throw new ConflictException("Replacement would uncover an active appointment. Move or cancel it explicitly first.");
            foreach (var row in existing) { row.IsActive = false; row.UpdatedAt = Now; }
        }
        db.EmployeeSchedules.AddRange(windows.Select(w => EmployeeSchedule.Create(access.TenantId, employee, w.Date, w.StartsAt, w.EndsAt)));
        Audit(actor, access.TenantId, employee, "schedule-bulk-applied", $"{windows.Count} windows applied; explicit replacement: {replace}.");
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AvailabilityExceptionDto>> GetExceptionsAsync(Guid actor, DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ManageSchedules, ct);
        if (end <= start || end - start > TimeSpan.FromDays(367)) throw new RequestValidationException("Select a range of at most 367 days.");
        return await db.AvailabilityExceptions.AsNoTracking().Where(x => x.StartsAtUtc < end.UtcDateTime && x.EndsAtUtc > start.UtcDateTime)
            .OrderBy(x => x.StartsAtUtc).Select(x => new AvailabilityExceptionDto(x.Id, x.EmployeeId, x.Kind,
                new DateTimeOffset(x.StartsAtUtc), new DateTimeOffset(x.EndsAtUtc), x.Reason)).ToListAsync(ct);
    }

    public async Task<Guid> AddExceptionAsync(Guid actor, CreateAvailabilityExceptionDto request, CancellationToken ct)
    {
        AvailabilityException exception;
        try { exception = AvailabilityException.Create(db.TenantId ?? Guid.Empty, request.EmployeeId, request.Kind,
            request.StartsAt.UtcDateTime, request.EndsAt.UtcDateTime, request.Reason); }
        catch (ArgumentException e) { throw new RequestValidationException(e.Message); }
        if (exception.StartsAtUtc < Now || exception.EndsAtUtc - exception.StartsAtUtc > TimeSpan.FromDays(366))
            throw new RequestValidationException("Exceptions must start in the future and last at most 366 days.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var access = await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ManageSchedules, ct);
        await BusinessBookingLock.AcquireByTenantAsync(db, access.TenantId);
        await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ManageSchedules, ct);
        var employees = await db.Employees.Where(x => request.EmployeeId == null || x.Id == request.EmployeeId).OrderBy(x => x.Id).Select(x => x.Id).ToListAsync(ct);
        if (employees.Count == 0 && request.EmployeeId.HasValue) throw new ResourceNotFoundException("Employee not found.");
        foreach (var employee in employees) await EmployeeBookingLock.AcquireAsync(db, access.TenantId, employee);
        if (await db.Appointments.AsNoTracking().WhereActiveLifecycle().AnyAsync(x => (request.EmployeeId == null || x.EmployeeId == request.EmployeeId) &&
            x.StartAtUtc < exception.EndsAtUtc && x.ReservedUntilUtc > exception.StartsAtUtc, ct))
            throw new ConflictException("An active appointment overlaps this exception. Move or cancel it explicitly first.");
        if (await db.QueueEntries.AsNoTracking().AnyAsync(x => (request.EmployeeId == null || x.EmployeeId == request.EmployeeId) &&
            (x.Status == QueueEntryStatus.Waiting || x.Status == QueueEntryStatus.Called || x.Status == QueueEntryStatus.Serving) &&
            x.JoinedAtUtc < exception.EndsAtUtc && (x.WindowEndsAtUtc == null || x.WindowEndsAtUtc > exception.StartsAtUtc), ct))
            throw new ConflictException("An active queue overlaps this exception. Close its active flow explicitly first.");
        db.AvailabilityExceptions.Add(exception); Audit(actor, access.TenantId, exception.Id, "availability-exception-created", request.Reason.Trim());
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return exception.Id;
    }

    public async Task RemoveExceptionAsync(Guid actor, Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var access = await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ManageSchedules, ct);
        await BusinessBookingLock.AcquireByTenantAsync(db, access.TenantId);
        await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ManageSchedules, ct);
        var row = await db.AvailabilityExceptions.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Exception not found.");
        row.IsActive = false; row.UpdatedAt = Now;
        Audit(actor, access.TenantId, id, "availability-exception-removed", "Availability exception removed.");
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<StaffPermissionDto>> GetPermissionsAsync(Guid actor, CancellationToken ct)
    {
        await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.None, ct, ownerOnly: true);
        return await db.Employees.AsNoTracking().OrderBy(x => x.User.FirstName)
            .Select(x => new StaffPermissionDto(x.Id, x.User.FirstName + " " + x.User.LastName, x.OperationPermissions)).ToListAsync(ct);
    }

    public async Task SetPermissionsAsync(Guid actor, Guid employeeId, UpdateStaffPermissionDto request, CancellationToken ct)
    {
        if ((request.Permissions & ~BusinessPermission.All) != 0) throw new RequestValidationException("Invalid permission mask.");
        if ((request.Permissions & BusinessPermission.ManageCalendar) != 0 && (request.Permissions & BusinessPermission.ViewCalendar) == 0)
            throw new RequestValidationException("Managing calendars also requires viewing calendars.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var access = await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.None, ct, ownerOnly: true);
        await BusinessBookingLock.AcquireByTenantAsync(db, access.TenantId);
        await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.None, ct, ownerOnly: true);
        await EmployeeBookingLock.AcquireAsync(db, access.TenantId, employeeId);
        var employee = await db.Employees.SingleAsync(x => x.Id == employeeId, ct);
        await db.Entry(employee).ReloadAsync(ct);
        employee.SetOperationPermissions(request.Permissions, Now);
        Audit(actor, access.TenantId, employeeId, "staff-permissions-updated", $"Permission mask: {(int)request.Permissions}.");
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    private async Task<StaffOperationsAccessDto> LockAsync(Guid actor, Guid employee, CancellationToken ct)
    {
        var access = await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ManageSchedules, ct);
        await BusinessBookingLock.AcquireByTenantAsync(db, access.TenantId);
        await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.ManageSchedules, ct);
        await EmployeeBookingLock.AcquireAsync(db, access.TenantId, employee); return access;
    }
    private void Audit(Guid actor, Guid tenant, Guid target, string action, string reason) => db.TrustAuditEvents.Add(
        new TrustAuditEvent { ActorUserId = actor, TenantId = tenant, TargetId = target, Action = action, Reason = reason, CreatedAt = Now });
    private void ValidateRange(DateOnly from, DateOnly to, string timeZone)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Now, TimeZoneInfo.FindSystemTimeZoneById(timeZone)));
        if (from < today || to < from || to.DayNumber - from.DayNumber > 90 || to > today.AddDays(366))
            throw new RequestValidationException("Use a future range of at most 91 days within the next year.");
    }
    private static void ValidateWindows(IEnumerable<(TimeOnly Start, TimeOnly End)> windows)
    {
        TimeOnly? previous = null;
        foreach (var window in windows.OrderBy(x => x.Start))
        {
            if (window.Start >= window.End || (previous.HasValue && window.Start < previous.Value))
                throw new RequestValidationException("Schedule windows must be ordered, non-overlapping and end after they start.");
            previous = window.End;
        }
    }
    internal static DateTime LocalUtc(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(time), DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local)) throw new RequestValidationException("This wall-clock time does not exist in the business time zone.");
        return zone.IsAmbiguousTime(local) ? new DateTimeOffset(local, zone.GetAmbiguousTimeOffsets(local).Max()).UtcDateTime : TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }
}
