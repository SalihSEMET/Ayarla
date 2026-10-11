using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Ayarla.WebAPI.BackgroundJobs;
using Microsoft.EntityFrameworkCore;
using Ayarla.Application.Interfaces;
using Ayarla.WebAPI.Hubs;
using Ayarla.WebAPI.Realtime;
using Microsoft.AspNetCore.SignalR;
using Ayarla.Application.DTOs.Attendance;

namespace Ayarla.WebAPI.Demo;

// No Hangfire server, old baseline jobs, SMTP or external push in public demo.
// Work only with active leases, each in a NEW scope bound before context creation.
public sealed class DemoBackgroundService(IServiceScopeFactory scopes, DemoWorkspaceCatalog catalog,
    ILogger<DemoBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var lease in await catalog.ActiveAsync(stoppingToken))
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    deadline.CancelAfter(TimeSpan.FromSeconds(30));
                    var ct = deadline.Token;
                    try
                    {
                        await using var scope = scopes.CreateAsyncScope();
                        var services = scope.ServiceProvider;
                        services.GetRequiredService<DemoWorkspaceContext>().Assign(lease);
                        foreach (var subscription in services.GetRequiredService<AttendanceQrSubscriptionRegistry>().GetActiveSubscriptions().Where(x => x.WorkspaceId == lease.Id))
                        {
                            var recipients = await services.GetRequiredService<LiveRealtimeSessions>().RecipientsAsync<AttendanceQrHub>(null, subscription.TenantId, ct, lease.Id);
                            if (recipients.Count == 0) continue;
                            var provider = services.GetRequiredService<IAttendanceQrTokenProvider>();
                            var token = provider.Issue(subscription.BusinessId);
                            await services.GetRequiredService<IHubContext<AttendanceQrHub>>().Clients.Clients(recipients)
                                .SendAsync(AttendanceQrHub.QrCodeRefreshedEvent, new AttendanceQrCodeDto { Token = token.Token,
                                    ExpiresAtUtc = token.ExpiresAtUtc, RefreshAfterSeconds = provider.RefreshIntervalSeconds }, ct);
                        }
                        await services.GetRequiredService<IAppointmentPendingExpiryService>().ProcessExpiredAsync(ct);
                        await services.GetRequiredService<IAppointmentNoShowService>().ProcessOverdueAsync(ct);
                        await services.GetRequiredService<IQueueLifecycleService>().ReconcileAsync(ct);
                        await services.GetRequiredService<SlotWaitlistJob>().ProcessAsync(ct);
                        await services.GetRequiredService<IAppointmentReminderScheduleService>().ReconcileAsync(ct);
                        var db = services.GetRequiredService<AppDbContext>();
                        var now = DateTime.UtcNow;
                        // Match the dispatcher's 10-minute processing lease so a
                        // worker restart does not leave an attempt stuck forever.
                        var staleAttempt = now.AddMinutes(-10);
                        var due = await db.AppointmentReminders.IgnoreQueryFilters().AsNoTracking()
                            .Where(x => x.IsActive && x.DueAtUtc <= now &&
                                (x.Status == Ayarla.Domain.Enums.ReminderDeliveryStatus.Pending ||
                                 x.Status == Ayarla.Domain.Enums.ReminderDeliveryStatus.Failed ||
                                 x.Status == Ayarla.Domain.Enums.ReminderDeliveryStatus.Processing &&
                                 (x.LastAttemptAtUtc == null || x.LastAttemptAtUtc <= staleAttempt)))
                            .OrderBy(x => x.DueAtUtc).Select(x => x.Id).Take(25).ToListAsync(ct);
                        foreach (var id in due) await services.GetRequiredService<IAppointmentReminderDispatcher>().DispatchAsync(id, ct);
                        await services.GetRequiredService<NotificationOutboxProcessor>().ProcessAsync(ct);
                    }
                    catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { logger.LogWarning("Demo workspace background deadline reached."); }
                    catch (Exception e) when (e is not OperationCanceledException) { logger.LogWarning("Demo background work failed ({ErrorType}); baseline was not selected.", e.GetType().Name); }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("Demo catalog unavailable ({ErrorType}).", e.GetType().Name); }
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}

public sealed class DemoReminderScheduler : IAppointmentReminderJobScheduler
{
    // Due reminders remain durable in the VISITOR schema and are polled above.
    public string Schedule(Guid reminderId, DateTimeOffset dueAtUtc) => $"demo:{reminderId:N}";
}
