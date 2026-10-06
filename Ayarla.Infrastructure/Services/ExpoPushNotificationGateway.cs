using System.Net.Http.Json;
using System.Text.Json;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ayarla.Infrastructure.Services;

public sealed class ExpoPushNotificationGateway : IUserPushNotificationGateway
{
    public const string PushEndpoint = "https://exp.host/--/api/v2/push/send";
    private const int MaximumBatchSize = 100;
    private const string NotificationChannelId = "appointment-reminders";

    private readonly AppDbContext _context;
    private readonly HttpClient _httpClient;
    private readonly ILogger<ExpoPushNotificationGateway> _logger;

    public ExpoPushNotificationGateway(
        AppDbContext context,
        HttpClient httpClient,
        ILogger<ExpoPushNotificationGateway> logger)
    {
        _context = context;
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task SendAsync(
        UserPushNotification notification,
        CancellationToken cancellationToken = default)
    {
        if (notification.RecipientUserId == Guid.Empty)
        {
            throw new ArgumentException("Recipient user ID is required.", nameof(notification));
        }

        var registrations = await _context.DevicePushTokens
            .Where(item => item.UserId == notification.RecipientUserId)
            .OrderBy(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
        foreach (var batch in registrations.Chunk(MaximumBatchSize))
        {
            await SendBatchBestEffortAsync(batch, notification, cancellationToken);
        }
    }

    private async Task SendBatchBestEffortAsync(
        IReadOnlyList<Ayarla.Domain.Entities.Shared.DevicePushToken> registrations,
        UserPushNotification notification,
        CancellationToken cancellationToken)
    {
        try
        {
            var data = notification.Data.ToDictionary(pair => pair.Key, pair => pair.Value);
            data["idempotencyKey"] = notification.IdempotencyKey;
            data["recipientUserId"] = notification.RecipientUserId.ToString();
            var messages = registrations.Select(registration => new
            {
                to = registration.ExpoPushToken,
                title = notification.Title,
                body = notification.Body,
                data,
                channelId = NotificationChannelId,
                priority = "high"
            });
            using var response = await _httpClient.PostAsJsonAsync(
                PushEndpoint,
                messages,
                cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(
                stream,
                cancellationToken: cancellationToken);
            if (!document.RootElement.TryGetProperty("data", out var tickets) ||
                tickets.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            var index = 0;
            foreach (var ticket in tickets.EnumerateArray())
            {
                if (index >= registrations.Count)
                {
                    break;
                }

                if (IsUnregisteredDevice(ticket))
                {
                    registrations[index].Deactivate(DateTime.UtcNow);
                }
                index++;
            }

            if (_context.ChangeTracker.HasChanges())
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception exception) when (
            exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(
                exception,
                "Expo push delivery failed for user {RecipientUserId}; in-app delivery remains available.",
                notification.RecipientUserId);
        }
    }

    private static bool IsUnregisteredDevice(JsonElement ticket) =>
        ticket.TryGetProperty("status", out var status) &&
        status.GetString() == "error" &&
        ticket.TryGetProperty("details", out var details) &&
        details.TryGetProperty("error", out var error) &&
        error.GetString() == "DeviceNotRegistered";
}
