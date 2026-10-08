using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.Exceptions;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed partial class AppointmentManager
{
    public async Task<CalendarResultDto> GetCalendarAsync(Guid actor, DateOnly from, DateOnly to,
        Guid? employeeId, AppointmentStatus? status, CancellationToken ct)
    {
        var access = await BusinessOperationsAccess.RequireAsync(_context, actor, BusinessPermission.ViewCalendar, ct);
        if (from.Year is < 2000 or > 9997 || to.Year > 9997 || to < from || to.DayNumber - from.DayNumber > 30 ||
            (status.HasValue && !Enum.IsDefined(status.Value))) throw new RequestValidationException("Select a valid calendar range of at most 31 days.");
        var zone = ResolveTimeZone(access.TimeZoneId);
        var start = BusinessOperationsManager.LocalUtc(from, TimeOnly.MinValue, zone);
        var end = BusinessOperationsManager.LocalUtc(to.AddDays(1), TimeOnly.MinValue, zone);
        // Keep historical calendar rows when a staff/service account was deactivated.
        // Ignoring navigation filters requires an explicit tenant AND active appointment boundary.
        var rows = await _context.Appointments.IgnoreQueryFilters().AsNoTracking().Include(x => x.Customer).Include(x => x.Employee).ThenInclude(x => x.User)
            .Include(x => x.EmployeeService).Where(x => x.IsActive && x.TenantId == access.TenantId && x.StartAtUtc < end && x.EndAtUtc > start &&
                (employeeId == null || x.EmployeeId == employeeId) && (status == null || x.Status == status))
            .OrderBy(x => x.StartAtUtc).ThenBy(x => x.Id).Take(1001).ToListAsync(ct);
        if (rows.Count > 1000) throw new RequestValidationException("Narrow the calendar range or employee filter (maximum 1000 appointments).");
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var canManage = (access.Permissions & BusinessPermission.ManageCalendar) != 0;
        return new(access.TimeZoneId, rows.Select(x => new CalendarAppointmentDto(x.Id, x.EmployeeId, x.EmployeeServiceId,
            x.Customer.FirstName + " " + x.Customer.LastName, x.Employee.User.FirstName + " " + x.Employee.User.LastName,
            x.EmployeeService.ServiceName, new(x.StartAtUtc), new(x.EndAtUtc), x.Status, Convert.ToBase64String(x.RowVersion),
            canManage && x.Employee.IsActive && x.Employee.User.IsActive && !x.Employee.User.IsTrustSuspended && x.EmployeeService.IsActive && IsMovable(x, now), (access.Permissions & BusinessPermission.ViewFinance) != 0 ? x.TotalPrice : null,
            canManage ? AppointmentLifecyclePolicy.GetStaffAllowedActions(x, now, _noShowOptions) : [])).ToArray());
    }

    public async Task<IReadOnlyList<AvailableAppointmentSlotDto>> GetRescheduleSlotsAsync(Guid actor, Guid id, bool byCustomer, DateOnly date, CancellationToken ct)
    {
        var appointment = await GetOperationAppointmentAsync(actor, id, byCustomer, ct);
        EnsureMovable(appointment, byCustomer);
        if (date.Year is < 2000 or > 9997) throw new RequestValidationException("Invalid date.");
        var business = await GetBusinessReferenceAsync(await _context.Businesses.AsNoTracking()
            .Where(x => x.TenantId == appointment.TenantId).Select(x => x.Id).SingleAsync(ct));
        var service = await GetBookableServiceAsync(appointment.TenantId, appointment.EmployeeId, appointment.EmployeeServiceId);
        var slots = await CalculateAvailableSlotsAsync(appointment.TenantId, appointment.EmployeeId, service, date,
            ResolveTimeZone(business.TimeZoneId), business.OpeningHours, appointment.Id);
        return slots.Where(x => x.StartAtUtc != appointment.StartAtUtc).Select(x => new AvailableAppointmentSlotDto
            { StartAtUtc = new(x.StartAtUtc), EndAtUtc = new(x.EndAtUtc) }).ToArray();
    }

    public async Task RescheduleAsync(Guid actor, Guid appointmentId, bool byCustomer, RescheduleAppointmentDto request, CancellationToken ct)
    {
        if (request.RequestId == Guid.Empty || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length is < 3 or > 500)
            throw new RequestValidationException("A request ID and reason (3-500 characters) are required.");
        byte[] expected;
        try { expected = Convert.FromBase64String(request.ExpectedVersion ?? ""); }
        catch (FormatException) { throw new RequestValidationException("Invalid appointment version."); }
        if (expected.Length != 8) throw new RequestValidationException("Invalid appointment version.");
        var initial = await GetOperationAppointmentAsync(actor, appointmentId, byCustomer, ct);
        await using var tx = await _context.Database.BeginTransactionAsync(ct);
        await CustomerBookingLock.AcquireAsync(_context, initial.CustomerId, ct);
        await BusinessBookingLock.AcquireByTenantAsync(_context, initial.TenantId);
        if (!byCustomer) await BusinessOperationsAccess.RequireAsync(_context, actor, BusinessPermission.ManageCalendar, ct);
        await EmployeeBookingLock.AcquireAsync(_context, initial.TenantId, initial.EmployeeId);
        var replay = await _context.AppointmentMoves.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(x =>
            x.TenantId == initial.TenantId && x.AppointmentId == appointmentId && x.RequestId == request.RequestId, ct);
        if (replay is not null)
        {
            if (replay.ActorUserId != actor || replay.ByCustomer != byCustomer || replay.NewStartAtUtc != request.StartAt.UtcDateTime || replay.Reason != request.Reason.Trim())
                throw new ConflictException("This move request ID was used with a different payload.");
            await tx.CommitAsync(ct); return;
        }
        await _context.Entry(initial).ReloadAsync(ct);
        EnsureMovable(initial, byCustomer);
        if (!initial.RowVersion.SequenceEqual(expected)) throw new ConflictException("The appointment changed. Reload it before moving it.");
        if (request.StartAt.UtcDateTime == initial.StartAtUtc) throw new RequestValidationException("Choose a different appointment time.");
        var businessId = await _context.Businesses.AsNoTracking().Where(x => x.TenantId == initial.TenantId).Select(x => x.Id).SingleAsync(ct);
        var business = await GetBusinessReferenceAsync(businessId);
        var zone = ResolveTimeZone(business.TimeZoneId);
        var service = await GetBookableServiceAsync(initial.TenantId, initial.EmployeeId, initial.EmployeeServiceId);
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(request.StartAt.UtcDateTime, zone));
        var slots = await CalculateAvailableSlotsAsync(initial.TenantId, initial.EmployeeId, service, date, zone, business.OpeningHours, initial.Id);
        var slot = slots.SingleOrDefault(x => x.StartAtUtc == request.StartAt.UtcDateTime);
        if (slot == default) throw new ConflictException("The selected time is no longer available.");
        if (await _context.Appointments.IgnoreQueryFilters().AsNoTracking().WhereActiveLifecycle().AnyAsync(x => x.Id != initial.Id &&
            x.CustomerId == initial.CustomerId && x.StartAtUtc < slot.EndAtUtc && x.EndAtUtc > slot.StartAtUtc, ct))
            throw new ConflictException("The customer has an overlapping active appointment.");
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var reminders = await _context.AppointmentReminders.IgnoreQueryFilters().Where(x => x.TenantId == initial.TenantId && x.AppointmentId == initial.Id &&
            x.Status != ReminderDeliveryStatus.Delivered && x.Status != ReminderDeliveryStatus.Suppressed).ToListAsync(ct);
        foreach (var reminder in reminders) await _context.Entry(reminder).ReloadAsync(ct);
        if (reminders.Any(x => x.Status == ReminderDeliveryStatus.Processing && x.LastAttemptAtUtc > now.AddMinutes(-10)))
            throw new ConflictException("A reminder is being delivered. Please retry shortly.");
        foreach (var reminder in reminders.Where(x => x.Status != ReminderDeliveryStatus.Delivered && x.Status != ReminderDeliveryStatus.Suppressed)) reminder.Suppress(now);
        var move = new AppointmentMove { TenantId = initial.TenantId, AppointmentId = initial.Id, ActorUserId = actor,
            ByCustomer = byCustomer, RequestId = request.RequestId, PreviousStartAtUtc = initial.StartAtUtc, NewStartAtUtc = slot.StartAtUtc,
            Reason = request.Reason.Trim(), CreatedAt = now };
        var deadline = now.AddMinutes(_lifecycleOptions.PendingApprovalSlaMinutes);
        if (deadline > slot.StartAtUtc) deadline = slot.StartAtUtc;
        var history = initial.Reschedule(slot.StartAtUtc, slot.EndAtUtc, slot.ReservedUntilUtc, deadline, request.RequestId, byCustomer, now, actor, request.Reason);
        if (history is not null) _context.AppointmentStatusHistories.Add(history);
        _context.AppointmentMoves.Add(move);
        foreach (var definition in new[] { (AppointmentReminderType.OneDayBefore, slot.StartAtUtc.AddDays(-1)),
                     (AppointmentReminderType.TwoHoursBefore, slot.StartAtUtc.AddHours(-2)) }.Where(x => x.Item2 > now))
            _context.AppointmentReminders.Add(AppointmentReminder.Create(initial.TenantId, initial.Id, initial.CustomerId,
                definition.Item1, definition.Item2, slot.StartAtUtc, request.RequestId));
        try { await _context.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException e) { throw new ConflictException("The appointment or reminder changed. Reload and retry.", e); }
        // The existing durable reconciliation job schedules the new approved reminders after commit.
    }

    public async Task<Guid> CreateWalkInAsync(Guid actor, WalkInAppointmentDto request, CancellationToken ct)
    {
        var access = await BusinessOperationsAccess.RequireAsync(_context, actor, BusinessPermission.ManageCalendar, ct);
        if (string.IsNullOrWhiteSpace(request.CustomerEmail) || request.CustomerEmail.Length > 320) throw new RequestValidationException("A registered customer email is required.");
        var normalized = request.CustomerEmail.Trim().ToUpperInvariant();
        var customer = await _context.UserRoleAssignments.AsNoTracking().Where(x => x.Role == UserRole.Customer && x.TenantId == null &&
            x.User.NormalizedEmail == normalized && x.User.IsActive && !x.User.IsTrustSuspended).Select(x => (Guid?)x.UserId).SingleOrDefaultAsync(ct)
            ?? throw new ResourceNotFoundException("A registered customer was not found. Ask the customer to create an account first.");
        return await CreateAppointmentCoreAsync(customer, new CreateAppointmentDto { BookingRequestId = request.RequestId, BusinessId = access.BusinessId,
            EmployeeId = request.EmployeeId, EmployeeServiceId = request.EmployeeServiceId, StartAt = request.StartAt, CustomerNote = request.CustomerNote }, actor);
    }

    public async Task<AppointmentCalendarFileDto> ExportCalendarAsync(Guid actor, Guid id, bool byCustomer, CancellationToken ct)
    {
        var appointment = await GetOperationAppointmentAsync(actor, id, byCustomer, ct, readOnly: true);
        var service = await _context.EmployeeServices.IgnoreQueryFilters().AsNoTracking().Where(x => x.TenantId == appointment.TenantId && x.Id == appointment.EmployeeServiceId)
            .Select(x => x.ServiceName).SingleAsync(ct);
        var business = await _context.Businesses.AsNoTracking().Where(x => x.TenantId == appointment.TenantId).Select(x => x.Name).SingleAsync(ct);
        var sequence = await _context.AppointmentMoves.IgnoreQueryFilters().CountAsync(x => x.TenantId == appointment.TenantId && x.AppointmentId == id, ct)
            + await _context.AppointmentStatusHistories.IgnoreQueryFilters().CountAsync(x => x.TenantId == appointment.TenantId && x.AppointmentId == id, ct);
        return new($"ayarla-{id:N}.ics", AppointmentCalendarFormatter.Format(id, appointment.StartAtUtc, appointment.EndAtUtc,
            DateTime.SpecifyKind(appointment.UpdatedAt ?? appointment.CreatedAt, DateTimeKind.Utc), business + " — " + service, appointment.Status, sequence));
    }

    private async Task<Appointment> GetOperationAppointmentAsync(Guid actor, Guid id, bool byCustomer, CancellationToken ct, bool readOnly = false)
    {
        if (!byCustomer) await BusinessOperationsAccess.RequireAsync(_context, actor,
            readOnly ? BusinessPermission.ViewCalendar : BusinessPermission.ManageCalendar, ct);
        return await _context.Appointments.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Id == id && x.IsActive &&
            (byCustomer ? x.CustomerId == actor : x.TenantId == _context.TenantId), ct) ?? throw new ResourceNotFoundException("Appointment not found.");
    }
    private static bool IsMovable(Appointment appointment, DateTime now) => appointment.IsActive && now < appointment.StartAtUtc &&
        (appointment.Status is AppointmentStatus.Pending or AppointmentStatus.Approved) &&
        (appointment.Status != AppointmentStatus.Pending || now < appointment.ApprovalDeadlineAtUtc);
    private void EnsureMovable(Appointment appointment, bool byCustomer)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (!IsMovable(appointment, now) || (byCustomer && !AppointmentLifecyclePolicy.CanCustomerCancel(appointment, now, _lifecycleOptions)))
            throw new ConflictException("This appointment can no longer be moved.");
    }
}
