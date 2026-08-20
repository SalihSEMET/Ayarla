using Ayarla.Application.Interfaces.Notifications;
using Hangfire;

namespace Ayarla.WebAPI.BackgroundJobs;

public sealed class HangfireAppointmentReminderJobScheduler : IAppointmentReminderJobScheduler
{
    private readonly IBackgroundJobClient _backgroundJobs;

    public HangfireAppointmentReminderJobScheduler(IBackgroundJobClient backgroundJobs)
    {
        _backgroundJobs = backgroundJobs;
    }

    public string Schedule(Guid reminderId, DateTimeOffset dueAtUtc) =>
        _backgroundJobs.Schedule<IAppointmentReminderDispatcher>(
            dispatcher => dispatcher.DispatchAsync(reminderId, CancellationToken.None),
            dueAtUtc);
}
