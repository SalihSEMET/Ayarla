using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ayarla.Infrastructure.Services;

public sealed class AppointmentReminderScheduleService : IAppointmentReminderScheduleService
{
    private readonly AppDbContext _context;
    private readonly IAppointmentReminderJobScheduler _jobScheduler;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AppointmentReminderScheduleService> _logger;

    public AppointmentReminderScheduleService(
        AppDbContext context,
        IAppointmentReminderJobScheduler jobScheduler,
        TimeProvider timeProvider,
        ILogger<AppointmentReminderScheduleService> logger)
    {
        _context = context;
        _jobScheduler = jobScheduler;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task TryScheduleAsync(
        IReadOnlyCollection<Guid> reminderIds,
        CancellationToken cancellationToken = default)
    {
        var ids = reminderIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        var reminders = await _context.AppointmentReminders
            .IgnoreQueryFilters()
            .Where(reminder =>
                ids.Contains(reminder.Id) &&
                reminder.IsActive &&
                reminder.Appointment.IsActive &&
                reminder.Appointment.Status == AppointmentStatus.Approved &&
                reminder.BackgroundJobId == null &&
                (reminder.Status == ReminderDeliveryStatus.Pending ||
                 reminder.Status == ReminderDeliveryStatus.Failed))
            .OrderBy(reminder => reminder.DueAtUtc)
            .ToListAsync(cancellationToken);
        foreach (var reminder in reminders)
        {
            try
            {
                var jobId = _jobScheduler.Schedule(
                    reminder.Id,
                    new DateTimeOffset(reminder.DueAtUtc));
                reminder.AttachBackgroundJob(jobId, _timeProvider.GetUtcNow().UtcDateTime);
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Unable to schedule appointment reminder {ReminderId}; reconciliation will retry it.",
                    reminder.Id);
                _context.Entry(reminder).State = EntityState.Unchanged;
            }
        }
    }

    public async Task ReconcileAsync(CancellationToken cancellationToken = default)
    {
        var reminderIds = await _context.AppointmentReminders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(reminder =>
                reminder.IsActive &&
                reminder.Appointment.IsActive &&
                reminder.Appointment.Status == AppointmentStatus.Approved &&
                reminder.BackgroundJobId == null &&
                (reminder.Status == ReminderDeliveryStatus.Pending ||
                 reminder.Status == ReminderDeliveryStatus.Failed))
            .OrderBy(reminder => reminder.DueAtUtc)
            .Select(reminder => reminder.Id)
            .Take(500)
            .ToListAsync(cancellationToken);
        await TryScheduleAsync(reminderIds, cancellationToken);
    }
}
