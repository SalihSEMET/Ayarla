using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class AppointmentReminderDispatcher : IAppointmentReminderDispatcher
{
    private static readonly TimeSpan ProcessingLease = TimeSpan.FromMinutes(10);

    private readonly AppDbContext _context;
    private readonly IReminderNotificationGateway _notificationGateway;
    private readonly TimeProvider _timeProvider;

    public AppointmentReminderDispatcher(
        AppDbContext context,
        IReminderNotificationGateway notificationGateway,
        TimeProvider timeProvider)
    {
        _context = context;
        _notificationGateway = notificationGateway;
        _timeProvider = timeProvider;
    }

    public async Task DispatchAsync(
        Guid reminderId,
        CancellationToken cancellationToken = default)
    {
        if (reminderId == Guid.Empty)
        {
            throw new ArgumentException("Reminder ID is required.", nameof(reminderId));
        }

        var reminder = await _context.AppointmentReminders
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item => item.Id == reminderId && item.IsActive, cancellationToken)
            ?? throw new KeyNotFoundException("Appointment reminder not found.");
        if (reminder.Status is ReminderDeliveryStatus.Delivered or ReminderDeliveryStatus.Suppressed)
        {
            return;
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        if (reminder.Status == ReminderDeliveryStatus.Processing &&
            reminder.LastAttemptAtUtc > nowUtc.Subtract(ProcessingLease))
        {
            throw new InvalidOperationException("Appointment reminder is already being processed.");
        }

        if (reminder.DueAtUtc > nowUtc.AddSeconds(5))
        {
            throw new InvalidOperationException("Appointment reminder is not due yet.");
        }

        if (!reminder.BeginAttempt(nowUtc))
        {
            return;
        }

        await _context.SaveChangesAsync(cancellationToken);
        var notification = await (
            from appointment in _context.Appointments.IgnoreQueryFilters().AsNoTracking()
            join business in _context.Businesses.IgnoreQueryFilters().AsNoTracking()
                on appointment.TenantId equals business.TenantId
            where appointment.TenantId == reminder.TenantId &&
                  appointment.Id == reminder.AppointmentId
            select new
            {
                appointment.Status,
                appointment.StartAtUtc,
                AppointmentIsActive = appointment.IsActive,
                BusinessIsActive = business.IsActive,
                Notification = new AppointmentReminderNotification(
                    reminder.Id,
                    reminder.Id.ToString("N"),
                    reminder.RecipientUserId,
                    appointment.Id,
                    business.Id,
                    business.Name,
                    new DateTimeOffset(appointment.StartAtUtc),
                    reminder.Type)
            })
            .SingleAsync(cancellationToken);
        if (notification.StartAtUtc != reminder.AppointmentStartAtUtc || !notification.AppointmentIsActive ||
            !notification.BusinessIsActive ||
            notification.Status != AppointmentStatus.Approved)
        {
            reminder.Suppress(_timeProvider.GetUtcNow().UtcDateTime);
            await _context.SaveChangesAsync(cancellationToken);
            return;
        }

        try
        {
            await _notificationGateway.SendAsync(notification.Notification, cancellationToken);
            reminder.MarkDelivered(_timeProvider.GetUtcNow().UtcDateTime);
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            var error = exception.Message.Length <= 1000
                ? exception.Message
                : exception.Message[..1000];
            reminder.MarkFailed(error, _timeProvider.GetUtcNow().UtcDateTime);
            await _context.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }
}
