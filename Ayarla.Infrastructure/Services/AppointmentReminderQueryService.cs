using Ayarla.Application.DTOs.Notifications;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class AppointmentReminderQueryService : IAppointmentReminderQueryService
{
    private readonly AppDbContext _context;

    public AppointmentReminderQueryService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<AppointmentReminderDto>> GetForCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        if (customerId == Guid.Empty)
        {
            throw new RequestValidationException("Customer ID is required.");
        }

        var reminders = await (
            from reminder in _context.AppointmentReminders.IgnoreQueryFilters().AsNoTracking()
            join appointment in _context.Appointments.IgnoreQueryFilters().AsNoTracking()
                on new { reminder.TenantId, reminder.AppointmentId }
                equals new { appointment.TenantId, AppointmentId = appointment.Id }
            join business in _context.Businesses.AsNoTracking()
                on reminder.TenantId equals business.TenantId
            where reminder.RecipientUserId == customerId && reminder.IsActive
            orderby reminder.DueAtUtc descending, reminder.Id
            select new
            {
                ReminderId = reminder.Id,
                reminder.AppointmentId,
                BusinessId = business.Id,
                BusinessName = business.Name,
                business.TimeZoneId,
                appointment.StartAtUtc,
                reminder.Type,
                reminder.Status,
                reminder.DeliveredAtUtc
            })
            .Take(100)
            .ToListAsync(cancellationToken);
        return reminders
            .Select(reminder => new AppointmentReminderDto
            {
                ReminderId = reminder.ReminderId,
                AppointmentId = reminder.AppointmentId,
                BusinessId = reminder.BusinessId,
                BusinessName = reminder.BusinessName,
                TimeZoneId = reminder.TimeZoneId,
                AppointmentStartAtUtc = new DateTimeOffset(reminder.StartAtUtc),
                Type = reminder.Type,
                Status = reminder.Status,
                DeliveredAtUtc = reminder.DeliveredAtUtc.HasValue
                    ? new DateTimeOffset(reminder.DeliveredAtUtc.Value)
                    : null
            })
            .ToList();
    }
}
