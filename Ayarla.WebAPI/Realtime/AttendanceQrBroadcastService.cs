using Ayarla.Application.DTOs.Attendance;
using Ayarla.Application.Interfaces;
using Ayarla.WebAPI.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Ayarla.WebAPI.Realtime;

public sealed class AttendanceQrBroadcastService : BackgroundService
{
    private readonly AttendanceQrSubscriptionRegistry _registry;
    private readonly IAttendanceQrTokenProvider _tokenProvider;
    private readonly IHubContext<AttendanceQrHub> _hubContext;
    private readonly TimeProvider _timeProvider;
    private readonly LiveRealtimeSessions _sessions;

    public AttendanceQrBroadcastService(
        AttendanceQrSubscriptionRegistry registry,
        IAttendanceQrTokenProvider tokenProvider,
        IHubContext<AttendanceQrHub> hubContext,
        TimeProvider timeProvider,
        LiveRealtimeSessions sessions)
    {
        _registry = registry;
        _tokenProvider = tokenProvider;
        _hubContext = hubContext;
        _timeProvider = timeProvider;
        _sessions = sessions;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var nowUnix = _timeProvider.GetUtcNow().ToUnixTimeSeconds();
            var interval = _tokenProvider.RefreshIntervalSeconds;
            var nextBoundaryUnix = (nowUnix / interval + 1) * interval;
            await Task.Delay(
                TimeSpan.FromSeconds(nextBoundaryUnix - nowUnix),
                _timeProvider,
                stoppingToken);

            foreach (var subscription in _registry.GetActiveSubscriptions())
            {
                var recipients = await _sessions.RecipientsAsync<AttendanceQrHub>(null, subscription.TenantId, stoppingToken);
                if (recipients.Count == 0) continue;
                var token = _tokenProvider.Issue(subscription.BusinessId);
                await _hubContext.Clients
                    .Clients(recipients)
                    .SendAsync(
                        AttendanceQrHub.QrCodeRefreshedEvent,
                        new AttendanceQrCodeDto
                        {
                            Token = token.Token,
                            ExpiresAtUtc = token.ExpiresAtUtc,
                            RefreshAfterSeconds = _tokenProvider.RefreshIntervalSeconds
                        },
                        stoppingToken);
            }
        }
    }
}
