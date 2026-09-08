using System.Data;
using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Domain.Marketplace;
using Ayarla.Domain.Scheduling;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Services;

public sealed class AppointmentManager : IAppointmentManager
{
    private static readonly AppointmentStatus[] BlockingStatuses =
    [
        AppointmentStatus.Pending,
        AppointmentStatus.Approved,
        AppointmentStatus.CheckedIn,
        AppointmentStatus.InProgress
    ];

    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly AppointmentLifecycleOptions _lifecycleOptions;

    public AppointmentManager(
        AppDbContext context,
        TimeProvider timeProvider,
        AppointmentLifecycleOptions lifecycleOptions)
    {
        _context = context;
        _timeProvider = timeProvider;
        _lifecycleOptions = lifecycleOptions;
    }

    public async Task<List<AvailableAppointmentSlotDto>> GetAvailableTimeSlotsAsync(
        Guid businessId,
        Guid employeeId,
        Guid serviceId,
        DateOnly date)
    {
        var business = await GetBusinessReferenceAsync(businessId);
        var service = await GetBookableServiceAsync(business.TenantId, employeeId, serviceId);
        var timeZone = ResolveTimeZone(business.TimeZoneId);
        var slots = await CalculateAvailableSlotsAsync(
            business.TenantId,
            employeeId,
            service,
            date,
            timeZone,
            business.OpeningHours);

        return slots
            .Select(slot => new AvailableAppointmentSlotDto
            {
                StartAtUtc = new DateTimeOffset(slot.StartAtUtc),
                EndAtUtc = new DateTimeOffset(slot.EndAtUtc)
            })
            .ToList();
    }

    public async Task<Guid> CreateAppointmentAsync(Guid customerId, CreateAppointmentDto request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (customerId == Guid.Empty || request.BookingRequestId == Guid.Empty ||
            request.BusinessId == Guid.Empty || request.EmployeeId == Guid.Empty ||
            request.EmployeeServiceId == Guid.Empty)
        {
            throw new RequestValidationException(
                "Customer, booking request, business, employee and service identifiers are required.");
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var startAtUtc = request.StartAt.UtcDateTime;
        var normalizedCustomerNote = NormalizeCustomerNote(request.CustomerNote);

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        await AcquireCustomerBookingLockAsync(customerId);
        var replay = await FindBookingReplayAsync(customerId, request.BookingRequestId);
        if (replay is not null)
        {
            if (!replay.Matches(request, startAtUtc, normalizedCustomerNote))
            {
                throw new ConflictException(
                    "The booking request ID was already used with a different booking payload.");
            }

            await transaction.CommitAsync();
            return replay.AppointmentId;
        }

        if (startAtUtc <= nowUtc)
        {
            throw new RequestValidationException("Appointments must start in the future.");
        }

        var business = await GetBusinessReferenceAsync(request.BusinessId);
        await EmployeeBookingLock.AcquireAsync(
            _context,
            business.TenantId,
            request.EmployeeId);

        var service = await GetBookableServiceAsync(
            business.TenantId,
            request.EmployeeId,
            request.EmployeeServiceId);
        var timeZone = ResolveTimeZone(business.TimeZoneId);
        var localStart = TimeZoneInfo.ConvertTimeFromUtc(startAtUtc, timeZone);
        var localDate = DateOnly.FromDateTime(localStart);
        var availableSlots = await CalculateAvailableSlotsAsync(
            business.TenantId,
            request.EmployeeId,
            service,
            localDate,
            timeZone,
            business.OpeningHours);
        var selectedSlot = availableSlots.SingleOrDefault(slot => slot.StartAtUtc == startAtUtc);
        if (selectedSlot == default)
        {
            throw new ConflictException("The selected time is no longer available.");
        }

        if (!BusinessHoursEvaluator.IsOpenThroughout(
                business.OpeningHours,
                new DateTimeOffset(selectedSlot.StartAtUtc),
                new DateTimeOffset(selectedSlot.ReservedUntilUtc),
                timeZone))
        {
            throw new ConflictException(
                "The appointment and its reservation buffer must fit within business opening hours.");
        }

        var customerHasOverlap = await _context.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .WhereActiveLifecycle()
            .AnyAsync(appointment =>
                appointment.CustomerId == customerId &&
                appointment.StartAtUtc < selectedSlot.EndAtUtc &&
                appointment.EndAtUtc > selectedSlot.StartAtUtc);
        if (customerHasOverlap)
        {
            throw new ConflictException(
                "The customer already has an overlapping active appointment.");
        }

        var appointment = Appointment.Create(
            business.TenantId,
            customerId,
            request.EmployeeId,
            request.EmployeeServiceId,
            selectedSlot.StartAtUtc,
            selectedSlot.EndAtUtc,
            selectedSlot.ReservedUntilUtc,
            service.Price!.Value,
            normalizedCustomerNote,
            nowUtc,
            nowUtc.AddMinutes(_lifecycleOptions.PendingApprovalSlaMinutes) < startAtUtc
                ? nowUtc.AddMinutes(_lifecycleOptions.PendingApprovalSlaMinutes)
                : startAtUtc,
            request.BookingRequestId);
        _context.Appointments.Add(appointment);
        var reminders = new[]
            {
                (AppointmentReminderType.OneDayBefore, startAtUtc.AddDays(-1)),
                (AppointmentReminderType.TwoHoursBefore, startAtUtc.AddHours(-2))
            }
            .Where(definition => definition.Item2 > nowUtc)
            .Select(definition => AppointmentReminder.Create(
                business.TenantId,
                appointment.Id,
                customerId,
                definition.Item1,
                definition.Item2,
                startAtUtc))
            .ToArray();
        _context.AppointmentReminders.AddRange(reminders);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        return appointment.Id;
    }

    public async Task<IReadOnlyList<CustomerAppointmentDto>> GetCustomerAppointmentsAsync(
        Guid customerId)
    {
        if (customerId == Guid.Empty)
        {
            throw new RequestValidationException("Customer ID is required.");
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var cutoffMinutes = _lifecycleOptions.CustomerCancellationCutoffMinutes;
        var appointments = await (
            from appointment in _context.Appointments.IgnoreQueryFilters().AsNoTracking()
            join business in _context.Businesses.AsNoTracking()
                on appointment.TenantId equals business.TenantId
            where appointment.CustomerId == customerId && appointment.IsActive
            orderby appointment.StartAtUtc descending
            select new CustomerAppointmentDto
            {
                AppointmentId = appointment.Id,
                BusinessId = business.Id,
                BusinessName = business.Name,
                EmployeeId = appointment.EmployeeId,
                EmployeeName = appointment.Employee.User.FirstName + " " +
                    appointment.Employee.User.LastName,
                EmployeeServiceId = appointment.EmployeeServiceId,
                ServiceName = appointment.EmployeeService.ServiceName,
                StartAtUtc = new DateTimeOffset(appointment.StartAtUtc),
                EndAtUtc = new DateTimeOffset(appointment.EndAtUtc),
                Status = appointment.Status,
                StatusReason = appointment.StatusReason,
                StatusReasonNote = appointment.StatusReasonNote,
                StatusChangedAtUtc = new DateTimeOffset(appointment.StatusChangedAtUtc),
                ApprovalDeadlineAtUtc = new DateTimeOffset(appointment.ApprovalDeadlineAtUtc),
                CancelUntilUtc = new DateTimeOffset(
                    appointment.StartAtUtc.AddMinutes(-cutoffMinutes)),
                TotalPrice = appointment.TotalPrice,
                CustomerNote = appointment.CustomerNote,
                CanCancel = (appointment.Status == AppointmentStatus.Pending ||
                    appointment.Status == AppointmentStatus.Approved) &&
                    nowUtc < appointment.StartAtUtc.AddMinutes(-cutoffMinutes),
                CanReview = appointment.Status == AppointmentStatus.Completed &&
                    !appointment.Reviews.Any(review => review.CustomerId == customerId)
            }).ToListAsync();

        foreach (var appointment in appointments)
        {
            appointment.AllowedActions = appointment.CanCancel
                ? [AppointmentLifecycleAction.Cancel]
                : [];
        }

        return appointments;
    }

    public async Task CancelCustomerAppointmentAsync(
        Guid customerId,
        Guid appointmentId,
        CancelCustomerAppointmentDto request,
        CancellationToken cancellationToken = default)
    {
        if (customerId == Guid.Empty || appointmentId == Guid.Empty)
        {
            throw new RequestValidationException(
                "Customer and appointment identifiers are required.");
        }

        ArgumentNullException.ThrowIfNull(request);
        var reason = request.Reason?.Trim();
        if (reason is null || reason.Length is < 3 or > 500)
        {
            throw new RequestValidationException(
                "Cancellation reason must contain between 3 and 500 characters.");
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);
        var appointment = await _context.Appointments
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item =>
                item.Id == appointmentId &&
                item.CustomerId == customerId &&
                item.IsActive,
                cancellationToken)
            ?? throw new ResourceNotFoundException("Appointment not found.");
        var changedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        if (!AppointmentLifecyclePolicy.CanCustomerCancel(
                appointment,
                changedAtUtc,
                _lifecycleOptions))
        {
            throw new ConflictException(
                "The appointment can no longer be canceled by the customer.");
        }

        try
        {
            appointment.TransitionTo(
                AppointmentLifecycleAction.Cancel,
                AppointmentActorType.Customer,
                customerId,
                AppointmentStatusReason.CanceledByCustomer,
                reason,
                changedAtUtc);
        }
        catch (ArgumentException exception)
        {
            throw new RequestValidationException(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            throw new ConflictException(exception.Message, exception);
        }

        var reminders = await _context.AppointmentReminders
            .IgnoreQueryFilters()
            .Where(reminder =>
                reminder.TenantId == appointment.TenantId &&
                reminder.AppointmentId == appointment.Id &&
                reminder.Status != ReminderDeliveryStatus.Delivered &&
                reminder.Status != ReminderDeliveryStatus.Suppressed)
            .ToListAsync(cancellationToken);
        foreach (var reminder in reminders)
        {
            reminder.Suppress(changedAtUtc);
        }

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConflictException(
                "The appointment changed while the cancellation was being applied. Reload it and try again.",
                exception);
        }
    }

    private async Task<IReadOnlyList<AppointmentSlot>> CalculateAvailableSlotsAsync(
        Guid tenantId,
        Guid employeeId,
        EmployeeServiceEntity service,
        DateOnly date,
        TimeZoneInfo timeZone,
        IReadOnlyCollection<BusinessOpeningHour> businessOpeningHours)
    {
        var schedules = await _context.EmployeeSchedules
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(schedule =>
                schedule.TenantId == tenantId &&
                schedule.EmployeeId == employeeId &&
                schedule.WorkDate == date &&
                schedule.IsActive)
            .OrderBy(schedule => schedule.StartsAt)
            .ToListAsync();
        if (schedules.Count == 0)
        {
            return [];
        }

        var dayStartUtc = ConvertLocalToUtc(date, TimeOnly.MinValue, timeZone);
        var dayEndUtc = ConvertLocalToUtc(date.AddDays(1), TimeOnly.MinValue, timeZone);
        var existingBookings = await _context.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(appointment =>
                appointment.TenantId == tenantId &&
                appointment.EmployeeId == employeeId &&
                appointment.StartAtUtc < dayEndUtc &&
                appointment.ReservedUntilUtc > dayStartUtc &&
                BlockingStatuses.Contains(appointment.Status) &&
                appointment.IsActive)
            .Select(appointment => new BookingWindow(
                appointment.StartAtUtc,
                appointment.ReservedUntilUtc))
            .ToListAsync();

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        return schedules
            .SelectMany(schedule => AvailabilityCalculator.Calculate(
                ConvertLocalToUtc(date, schedule.StartsAt, timeZone),
                ConvertLocalToUtc(date, schedule.EndsAt, timeZone),
                service.DurationInMinutes!.Value,
                service.BufferInMinutes!.Value,
                existingBookings))
            .Where(slot => slot.StartAtUtc > nowUtc)
            .Where(slot => BusinessHoursEvaluator.IsOpenThroughout(
                businessOpeningHours,
                new DateTimeOffset(slot.StartAtUtc),
                new DateTimeOffset(slot.ReservedUntilUtc),
                timeZone))
            .DistinctBy(slot => slot.StartAtUtc)
            .OrderBy(slot => slot.StartAtUtc)
            .ToArray();
    }

    private async Task<EmployeeServiceEntity> GetBookableServiceAsync(
        Guid tenantId,
        Guid employeeId,
        Guid serviceId) =>
        await _context.EmployeeServices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(service =>
                service.TenantId == tenantId &&
                service.EmployeeId == employeeId &&
                service.Id == serviceId &&
                service.IsActive &&
                service.ApprovalStatus == ServiceApprovalStatus.Approved)
        ?? throw new ResourceNotFoundException("An active, approved service was not found.");

    private async Task<BusinessReference> GetBusinessReferenceAsync(Guid businessId)
    {
        if (businessId == Guid.Empty)
        {
            throw new RequestValidationException("Business ID is required.");
        }

        var business = await _context.Businesses
            .AsNoTracking()
            .Where(business => business.Id == businessId)
            .Select(business => new
            {
                business.Id,
                business.TenantId,
                business.TimeZoneId
            })
            .SingleOrDefaultAsync()
            ?? throw new ResourceNotFoundException("Business not found.");
        var openingHours = await _context.BusinessOpeningHours
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(hours => hours.BusinessId == business.Id && hours.IsActive)
            .OrderBy(hours => hours.DayOfWeek)
            .ToListAsync();
        return new BusinessReference(
            business.TenantId,
            business.TimeZoneId,
            openingHours);
    }

    private async Task AcquireCustomerBookingLockAsync(Guid customerId)
    {
        var lockedCustomers = await _context.Users
            .IgnoreQueryFilters()
            .Where(customer => customer.Id == customerId && customer.IsActive)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                customer => customer.AppointmentBookingRevision,
                customer => customer.AppointmentBookingRevision + 1));
        if (lockedCustomers != 1)
        {
            throw new ResourceNotFoundException("Active customer not found.");
        }
    }

    private async Task<BookingReplay?> FindBookingReplayAsync(
        Guid customerId,
        Guid bookingRequestId) => await (
        from appointment in _context.Appointments.IgnoreQueryFilters().AsNoTracking()
        join business in _context.Businesses.IgnoreQueryFilters().AsNoTracking()
            on appointment.TenantId equals business.TenantId
        where appointment.CustomerId == customerId &&
              appointment.BookingRequestId == bookingRequestId
        select new BookingReplay(
            appointment.Id,
            business.Id,
            appointment.EmployeeId,
            appointment.EmployeeServiceId,
            appointment.StartAtUtc,
            appointment.CustomerNote))
        .SingleOrDefaultAsync();

    private static string? NormalizeCustomerNote(string? customerNote)
    {
        var normalized = string.IsNullOrWhiteSpace(customerNote)
            ? null
            : customerNote.Trim();
        if (normalized?.Length > 1000)
        {
            throw new RequestValidationException(
                "Customer note cannot exceed 1000 characters.");
        }

        return normalized;
    }

    private static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException exception)
        {
            throw new InvalidOperationException("The business time zone is invalid.", exception);
        }
        catch (InvalidTimeZoneException exception)
        {
            throw new InvalidOperationException("The business time zone is invalid.", exception);
        }
    }

    private static DateTime ConvertLocalToUtc(
        DateOnly date,
        TimeOnly time,
        TimeZoneInfo timeZone)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(time), DateTimeKind.Unspecified);
        if (timeZone.IsInvalidTime(local))
        {
            throw new InvalidOperationException("The schedule contains a time skipped by daylight saving.");
        }

        if (timeZone.IsAmbiguousTime(local))
        {
            var offset = timeZone.GetAmbiguousTimeOffsets(local).Max();
            return new DateTimeOffset(local, offset).UtcDateTime;
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, timeZone);
    }

    private sealed record BusinessReference(
        Guid TenantId,
        string TimeZoneId,
        IReadOnlyCollection<BusinessOpeningHour> OpeningHours);

    private sealed record BookingReplay(
        Guid AppointmentId,
        Guid BusinessId,
        Guid EmployeeId,
        Guid EmployeeServiceId,
        DateTime StartAtUtc,
        string? CustomerNote)
    {
        public bool Matches(
            CreateAppointmentDto request,
            DateTime normalizedStartAtUtc,
            string? normalizedCustomerNote) =>
            BusinessId == request.BusinessId &&
            EmployeeId == request.EmployeeId &&
            EmployeeServiceId == request.EmployeeServiceId &&
            StartAtUtc == normalizedStartAtUtc &&
            string.Equals(
                CustomerNote,
                normalizedCustomerNote,
                StringComparison.Ordinal);
    }
}
