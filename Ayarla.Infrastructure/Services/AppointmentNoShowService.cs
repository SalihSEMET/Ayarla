using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.Notifications;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ayarla.Infrastructure.Services;

public sealed class AppointmentNoShowService : IAppointmentNoShowService
{
    private readonly AppDbContext _context;
    private readonly AppointmentNoShowOptions _options;
    private readonly IUserPushNotificationGateway _pushNotifications;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AppointmentNoShowService> _logger;

    public AppointmentNoShowService(
        AppDbContext context,
        AppointmentNoShowOptions options,
        IUserPushNotificationGateway pushNotifications,
        TimeProvider timeProvider,
        ILogger<AppointmentNoShowService> logger)
    {
        _context = context;
        _options = options;
        _pushNotifications = pushNotifications;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<int> ProcessOverdueAsync(CancellationToken cancellationToken = default)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var cutoffUtc = nowUtc.AddMinutes(-_options.GracePeriodMinutes);
        var appointmentIds = await _context.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(appointment =>
                appointment.IsActive &&
                appointment.Status == AppointmentStatus.Approved &&
                appointment.EndAtUtc <= cutoffUtc)
            .OrderBy(appointment => appointment.EndAtUtc)
            .Select(appointment => appointment.Id)
            .Take(_options.BatchSize)
            .ToListAsync(cancellationToken);
        var processedCount = 0;

        foreach (var appointmentId in appointmentIds)
        {
            _context.ChangeTracker.Clear();
            var appointment = await _context.Appointments
                .IgnoreQueryFilters()
                .SingleOrDefaultAsync(
                    item => item.Id == appointmentId && item.IsActive,
                    cancellationToken);
            if (appointment?.Status != AppointmentStatus.Approved ||
                appointment.EndAtUtc > cutoffUtc)
            {
                continue;
            }

            var reminders = await _context.AppointmentReminders
                .IgnoreQueryFilters()
                .Where(reminder =>
                    reminder.TenantId == appointment.TenantId &&
                    reminder.AppointmentId == appointment.Id &&
                    reminder.Status != ReminderDeliveryStatus.Delivered &&
                    reminder.Status != ReminderDeliveryStatus.Suppressed)
                .ToListAsync(cancellationToken);
            var history = appointment.TransitionTo(
                AppointmentLifecycleAction.MarkNoShow,
                AppointmentActorType.System,
                actorUserId: null,
                AppointmentStatusReason.AutomaticNoShow,
                reasonNote: null,
                nowUtc);
            _context.AppointmentStatusHistories.Add(history);
            foreach (var reminder in reminders)
            {
                reminder.Suppress(nowUtc);
            }

            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                _logger.LogInformation(
                    "Appointment {AppointmentId} changed while no-show automation was running.",
                    appointmentId);
                continue;
            }

            processedCount++;
            var business = await _context.Businesses
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(item => item.TenantId == appointment.TenantId)
                .Select(item => new { item.Id, item.Name })
                .SingleAsync(cancellationToken);
            try
            {
                await _pushNotifications.SendAsync(
                    new UserPushNotification(
                        appointment.CustomerId,
                        "Randevu durumu güncellendi",
                        $"{business.Name} randevun katılım olmadı olarak işaretlendi.",
                        new Dictionary<string, string>
                        {
                            ["type"] = "appointment-no-show",
                            ["appointmentId"] = appointment.Id.ToString(),
                            ["businessId"] = business.Id.ToString(),
                            ["url"] = "/customer/appointments"
                        },
                        $"appointment-no-show-{appointment.Id:N}"),
                    cancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "No-show push notification failed for appointment {AppointmentId}.",
                    appointment.Id);
            }
        }

        return processedCount;
    }
}
