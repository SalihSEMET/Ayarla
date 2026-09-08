using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.Notifications;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ayarla.Infrastructure.Services;

public sealed class AppointmentPendingExpiryService : IAppointmentPendingExpiryService
{
    private readonly AppDbContext _context;
    private readonly AppointmentLifecycleOptions _options;
    private readonly IUserPushNotificationGateway _pushNotifications;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AppointmentPendingExpiryService> _logger;

    public AppointmentPendingExpiryService(
        AppDbContext context,
        AppointmentLifecycleOptions options,
        IUserPushNotificationGateway pushNotifications,
        TimeProvider timeProvider,
        ILogger<AppointmentPendingExpiryService> logger)
    {
        _context = context;
        _options = options;
        _pushNotifications = pushNotifications;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<int> ProcessExpiredAsync(CancellationToken cancellationToken = default)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var appointmentIds = await _context.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(appointment =>
                appointment.IsActive &&
                appointment.Status == AppointmentStatus.Pending &&
                appointment.ApprovalDeadlineAtUtc <= nowUtc)
            .OrderBy(appointment => appointment.ApprovalDeadlineAtUtc)
            .ThenBy(appointment => appointment.Id)
            .Select(appointment => appointment.Id)
            .Take(_options.ExpiryBatchSize)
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
            if (appointment?.Status != AppointmentStatus.Pending ||
                appointment.ApprovalDeadlineAtUtc > nowUtc)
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
                AppointmentLifecycleAction.Cancel,
                AppointmentActorType.System,
                actorUserId: null,
                AppointmentStatusReason.ApprovalExpired,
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
                    "Appointment {AppointmentId} changed while pending expiry was running.",
                    appointmentId);
                continue;
            }

            processedCount++;
            await NotifyCustomerBestEffortAsync(appointment, cancellationToken);
        }

        return processedCount;
    }

    private async Task NotifyCustomerBestEffortAsync(
        Ayarla.Domain.Entities.Tenant.Appointment appointment,
        CancellationToken cancellationToken)
    {
        try
        {
            var business = await _context.Businesses
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(item => item.TenantId == appointment.TenantId)
                .Select(item => new { item.Id, item.Name })
                .SingleAsync(cancellationToken);
            await _pushNotifications.SendAsync(
                new UserPushNotification(
                    appointment.CustomerId,
                    "Randevu talebinin süresi doldu",
                    $"{business.Name} randevu talebini süre içinde onaylamadı.",
                    new Dictionary<string, string>
                    {
                        ["type"] = "appointment-expired",
                        ["appointmentId"] = appointment.Id.ToString(),
                        ["businessId"] = business.Id.ToString(),
                        ["url"] = "/customer/appointments"
                    },
                    $"appointment-expired-{appointment.Id:N}"),
                cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Pending-expiry push notification failed for appointment {AppointmentId}.",
                appointment.Id);
        }
    }
}
