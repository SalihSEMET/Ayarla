using System.Data;
using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Domain.Scheduling;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Services;

public sealed class AppointmentManager : IAppointmentManager
{
    private static readonly AppointmentStatus[] BlockingStatuses =
        [AppointmentStatus.Pending, AppointmentStatus.Approved];

    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly IAppointmentReminderScheduleService _reminderScheduleService;

    public AppointmentManager(
        AppDbContext context,
        TimeProvider timeProvider,
        IAppointmentReminderScheduleService reminderScheduleService)
    {
        _context = context;
        _timeProvider = timeProvider;
        _reminderScheduleService = reminderScheduleService;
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
            timeZone);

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
        var startAtUtc = request.StartAt.UtcDateTime;
        if (startAtUtc <= _timeProvider.GetUtcNow().UtcDateTime)
        {
            throw new RequestValidationException("Appointments must start in the future.");
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var business = await GetBusinessReferenceAsync(request.BusinessId);

        var lockedEmployees = await _context.Employees
            .IgnoreQueryFilters()
            .Where(employee =>
                employee.TenantId == business.TenantId &&
                employee.Id == request.EmployeeId &&
                employee.IsActive)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                employee => employee.BookingRevision,
                employee => employee.BookingRevision + 1));
        if (lockedEmployees != 1)
        {
            throw new ResourceNotFoundException("Active employee not found.");
        }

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
            timeZone);
        var selectedSlot = availableSlots.SingleOrDefault(slot => slot.StartAtUtc == startAtUtc);
        if (selectedSlot == default)
        {
            throw new ConflictException("The selected time is no longer available.");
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
            request.CustomerNote);
        _context.Appointments.Add(appointment);
        var reminders = new[]
            {
                (AppointmentReminderType.OneDayBefore, startAtUtc.AddDays(-1)),
                (AppointmentReminderType.TwoHoursBefore, startAtUtc.AddHours(-2))
            }
            .Where(definition => definition.Item2 > _timeProvider.GetUtcNow().UtcDateTime)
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
        await _reminderScheduleService.TryScheduleAsync(
            reminders.Select(reminder => reminder.Id).ToArray());
        return appointment.Id;
    }

    public async Task<IReadOnlyList<CustomerAppointmentDto>> GetCustomerAppointmentsAsync(
        Guid customerId)
    {
        if (customerId == Guid.Empty)
        {
            throw new RequestValidationException("Customer ID is required.");
        }

        var appointments =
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
                TotalPrice = appointment.TotalPrice,
                CustomerNote = appointment.CustomerNote,
                CanCancel = appointment.Status == AppointmentStatus.Pending ||
                    appointment.Status == AppointmentStatus.Approved,
                CanReview = appointment.Status == AppointmentStatus.Completed &&
                    !appointment.Reviews.Any(review => review.CustomerId == customerId)
            };

        return await appointments.ToListAsync();
    }

    public async Task CancelCustomerAppointmentAsync(Guid customerId, Guid appointmentId)
    {
        if (customerId == Guid.Empty || appointmentId == Guid.Empty)
        {
            throw new RequestValidationException(
                "Customer and appointment identifiers are required.");
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var appointment = await _context.Appointments
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item =>
                item.Id == appointmentId &&
                item.CustomerId == customerId &&
                item.IsActive)
            ?? throw new ResourceNotFoundException("Appointment not found.");
        var changedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        try
        {
            appointment.TransitionTo(AppointmentStatus.Canceled, changedAtUtc);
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
            .ToListAsync();
        foreach (var reminder in reminders)
        {
            reminder.Suppress(changedAtUtc);
        }

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private async Task<IReadOnlyList<AppointmentSlot>> CalculateAvailableSlotsAsync(
        Guid tenantId,
        Guid employeeId,
        EmployeeServiceEntity service,
        DateOnly date,
        TimeZoneInfo timeZone)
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

        return await _context.Businesses
            .AsNoTracking()
            .Where(business => business.Id == businessId)
            .Select(business => new BusinessReference(business.TenantId, business.TimeZoneId))
            .SingleOrDefaultAsync()
            ?? throw new ResourceNotFoundException("Business not found.");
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

    private sealed record BusinessReference(Guid TenantId, string TimeZoneId);
}
