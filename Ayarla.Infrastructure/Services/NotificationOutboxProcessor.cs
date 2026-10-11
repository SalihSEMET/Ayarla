using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ayarla.Infrastructure.Services;

/// <summary>Bounded, leased channel delivery. HTTP outcomes are never part of a domain transaction.</summary>
public sealed class NotificationOutboxProcessor(AppDbContext context, HttpClient httpClient,
    INotificationRealtimeGateway realtime, INotificationPresence presence, TimeProvider clock,
    ILogger<NotificationOutboxProcessor> logger)
{
    private const int MaximumAttempts = 8;
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);
    private static readonly HashSet<string> KnownErrors = ["DeviceNotRegistered", "MessageTooBig", "MessageRateExceeded",
        "MismatchSenderId", "InvalidCredentials", "ExpoUnavailable", "InvalidExpoResponse", "ReceiptPending", "ReceiptExpired"];

    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await context.NotificationOutbox.Where(x => x.AttemptCount >= MaximumAttempts &&
            (x.Status == NotificationDeliveryStatus.Pending || x.Status == NotificationDeliveryStatus.Retry ||
             (x.Status == NotificationDeliveryStatus.Processing && x.LeaseUntilUtc < now)))
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.Status, NotificationDeliveryStatus.Failed)
                .SetProperty(x => x.LastErrorCode, "RetryExhausted").SetProperty(x => x.LeaseId, (Guid?)null)
                .SetProperty(x => x.LeaseUntilUtc, (DateTime?)null), cancellationToken);
        var ids = await context.NotificationOutbox.AsNoTracking().Where(x => x.AttemptCount < MaximumAttempts &&
            ((x.Status == NotificationDeliveryStatus.Pending || x.Status == NotificationDeliveryStatus.Retry) && x.NextAttemptAtUtc <= now ||
             x.Status == NotificationDeliveryStatus.Processing && x.LeaseUntilUtc < now))
            .OrderBy(x => x.NextAttemptAtUtc).Select(x => x.Id).Take(50).ToListAsync(cancellationToken);
        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            context.ChangeTracker.Clear();
            var lease = Guid.NewGuid();
            var claimed = await context.NotificationOutbox.Where(x => x.Id == id && x.AttemptCount < MaximumAttempts &&
                ((x.Status == NotificationDeliveryStatus.Pending || x.Status == NotificationDeliveryStatus.Retry) && x.NextAttemptAtUtc <= now ||
                 x.Status == NotificationDeliveryStatus.Processing && x.LeaseUntilUtc < now))
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.Status, NotificationDeliveryStatus.Processing)
                    .SetProperty(x => x.LeaseId, lease).SetProperty(x => x.LeaseUntilUtc, now.Add(LeaseDuration))
                    .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1), cancellationToken);
            if (claimed == 0) continue;
            var item = await context.NotificationOutbox.AsNoTracking().Include(x => x.Notification).SingleAsync(x => x.Id == id, cancellationToken);
            try
            {
                var notification = item.Notification;
                if (context.DemoWorkspace?.Enabled == true && item.Channel == NotificationChannel.Expo)
                {
                    await FinishAsync(item, lease, NotificationDeliveryStatus.Skipped, null, cancellationToken);
                    continue; // Public sandbox never sends notifications to real devices.
                }
                var activeUser = await context.Users.AnyAsync(x => x.Id == notification.RecipientUserId, cancellationToken);
                var enabled = !await context.NotificationPreferences.AnyAsync(x => x.UserId == notification.RecipientUserId &&
                    x.Category == notification.Category && !x.PushEnabled, cancellationToken);
                if (!activeUser || !notification.IsActive || item.Channel == NotificationChannel.Expo &&
                    (!enabled || notification.Category == "chat" && (notification.ReadAtUtc.HasValue || presence.IsOnline(notification.RecipientUserId))))
                {
                    await FinishAsync(item, lease, NotificationDeliveryStatus.Skipped, null, cancellationToken);
                    continue;
                }
                if (item.Channel == NotificationChannel.Realtime)
                {
                    var timeZoneId = notification.TenantId.HasValue
                        ? await context.Businesses.IgnoreQueryFilters().Where(business => business.TenantId == notification.TenantId.Value)
                            .Select(business => business.TimeZoneId).SingleOrDefaultAsync(cancellationToken)
                        : null;
                    await realtime.SendAsync(NotificationInboxService.ToDto(notification, timeZoneId ?? "Europe/Istanbul") with { AllowDevicePresentation = enabled }, notification.DataJson, cancellationToken);
                    await FinishAsync(item, lease, NotificationDeliveryStatus.Succeeded, null, cancellationToken);
                }
                else await SendPushAsync(item, lease, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or DbUpdateConcurrencyException)
            {
                context.ChangeTracker.Clear();
                logger.LogWarning("Notification channel {Channel} attempt failed ({ErrorType}); retry is durable.", item.Channel, error.GetType().Name);
                await RetryAsync(item, lease, "DeliveryUnavailable", cancellationToken);
            }
        }
    }

    private async Task SendPushAsync(NotificationOutbox item, Guid lease, CancellationToken cancellationToken)
    {
        var notification = item.Notification;
        var devices = await context.DevicePushTokens.AsNoTracking().Where(x => x.UserId == notification.RecipientUserId)
            .OrderBy(x => x.Id).ToListAsync(cancellationToken);
        var existing = await context.NotificationPushReceipts.Where(x => x.OutboxId == item.Id).ToListAsync(cancellationToken);
        var retry = false;
        foreach (var device in devices)
        {
            // Refresh the lease between requests; an expired or replaced lease may not send more messages.
            var renewed = await context.NotificationOutbox.Where(x => x.Id == item.Id && x.LeaseId == lease && x.LeaseUntilUtc > clock.GetUtcNow().UtcDateTime)
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.LeaseUntilUtc, clock.GetUtcNow().UtcDateTime.Add(LeaseDuration)), cancellationToken);
            if (renewed == 0) return;
            var fingerprint = Fingerprint(device.ExpoPushToken);
            var receipt = existing.FirstOrDefault(x => x.DevicePushTokenId == device.Id);
            if (receipt is not null && receipt.Status != PushReceiptStatus.NeedsSend) continue;
            if (receipt is not null && receipt.TokenFingerprint != fingerprint)
            {
                receipt.Status = PushReceiptStatus.Failed;
                receipt.LastErrorCode = "RegistrationChanged";
                await context.SaveChangesAsync(cancellationToken);
                continue;
            }
            if (receipt is null)
            {
                receipt = new NotificationPushReceipt { OutboxId = item.Id, DevicePushTokenId = device.Id,
                    TokenFingerprint = fingerprint, NextCheckAtUtc = clock.GetUtcNow().UtcDateTime };
                context.NotificationPushReceipts.Add(receipt);
                await context.SaveChangesAsync(cancellationToken);
            }
            // Reassignment/sign-out/rotation may have occurred after enumerating devices.
            if (!await context.DevicePushTokens.AnyAsync(x => x.Id == device.Id && x.UserId == notification.RecipientUserId &&
                x.ExpoPushToken == device.ExpoPushToken, cancellationToken)) continue;
            var data = new { notificationId = notification.Id, idempotencyKey = notification.IdempotencyKey,
                recipientUserId = notification.RecipientUserId.ToString(), type = notification.Type, url = notification.TargetUrl };
            using var response = await httpClient.PostAsJsonAsync(ExpoPushNotificationGateway.PushEndpoint,
                new[] { new { to = device.ExpoPushToken, title = notification.Title, body = notification.Body, data,
                    sound = "default", channelId = "appointment-reminders", priority = "high" } }, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                receipt.LastErrorCode = "ExpoUnavailable";
                retry = true;
            }
            else
            {
                using var document = await ReadDocumentAsync(response, cancellationToken);
                if (!document.RootElement.TryGetProperty("data", out var tickets) || tickets.ValueKind != JsonValueKind.Array || tickets.GetArrayLength() != 1)
                    throw new JsonException("Invalid Expo ticket envelope.");
                var ticket = tickets[0];
                if (IsOk(ticket) && ticket.TryGetProperty("id", out var ticketId) && ticketId.ValueKind == JsonValueKind.String && ticketId.GetString() is { Length: > 0 and <= 200 } value)
                {
                    receipt.TicketId = value;
                    receipt.Status = PushReceiptStatus.Accepted;
                    receipt.AcceptedAtUtc = clock.GetUtcNow().UtcDateTime;
                    receipt.NextCheckAtUtc = receipt.AcceptedAtUtc.Value.AddMinutes(15);
                    receipt.LastErrorCode = null;
                }
                else
                {
                    var code = ErrorCode(ticket);
                    receipt.LastErrorCode = code;
                    if (code == "DeviceNotRegistered") await DeactivateAsync(receipt, notification.RecipientUserId, cancellationToken);
                    if (IsPermanent(code)) receipt.Status = PushReceiptStatus.Failed;
                    else retry = true;
                }
            }
            await context.SaveChangesAsync(cancellationToken);
        }
        if (retry) await RetryAsync(item, lease, "PushRetryPending", cancellationToken);
        else
        {
            var receipts = await context.NotificationPushReceipts.AsNoTracking().Where(x => x.OutboxId == item.Id).ToListAsync(cancellationToken);
            var status = receipts.Any(x => x.Status is PushReceiptStatus.Accepted or PushReceiptStatus.ProviderAccepted)
                ? NotificationDeliveryStatus.Succeeded : devices.Count == 0 ? NotificationDeliveryStatus.Skipped : NotificationDeliveryStatus.Failed;
            await FinishAsync(item, lease, status, status == NotificationDeliveryStatus.Failed ? "NoAcceptedDevice" : null, cancellationToken);
        }
    }

    public async Task CheckReceiptsAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var ids = await context.NotificationPushReceipts.AsNoTracking().Where(x => x.Status == PushReceiptStatus.Accepted &&
            x.NextCheckAtUtc <= now && (x.LeaseUntilUtc == null || x.LeaseUntilUtc < now))
            .OrderBy(x => x.NextCheckAtUtc).Select(x => x.Id).Take(100).ToListAsync(cancellationToken);
        foreach (var id in ids)
        {
            context.ChangeTracker.Clear();
            var lease = Guid.NewGuid();
            if (await context.NotificationPushReceipts.Where(x => x.Id == id && x.Status == PushReceiptStatus.Accepted &&
                x.NextCheckAtUtc <= now && (x.LeaseUntilUtc == null || x.LeaseUntilUtc < now))
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.LeaseId, lease).SetProperty(x => x.LeaseUntilUtc, now.Add(LeaseDuration)), cancellationToken) == 0) continue;
            var receipt = await context.NotificationPushReceipts.Include(x => x.Outbox).ThenInclude(x => x.Notification).SingleAsync(x => x.Id == id, cancellationToken);
            string? resendCode = null;
            try
            {
                receipt.CheckCount++;
                if (receipt.AcceptedAtUtc <= now.AddHours(-24))
                { receipt.Status = PushReceiptStatus.Unknown; receipt.LastErrorCode = "ReceiptExpired"; }
                else
                {
                    using var response = await httpClient.PostAsJsonAsync(
                        "https://exp.host/--/api/v2/push/getReceipts", new { ids = new[] { receipt.TicketId } }, cancellationToken);
                    response.EnsureSuccessStatusCode();
                    using var document = await ReadDocumentAsync(response, cancellationToken);
                    if (!document.RootElement.TryGetProperty("data", out var results) || results.ValueKind != JsonValueKind.Object)
                        throw new JsonException("Invalid Expo receipt envelope.");
                    if (!results.TryGetProperty(receipt.TicketId!, out var result)) receipt.LastErrorCode = "ReceiptPending";
                    else if (IsOk(result)) { receipt.Status = PushReceiptStatus.ProviderAccepted; receipt.LastErrorCode = null; }
                    else
                    {
                        var code = ErrorCode(result);
                        receipt.LastErrorCode = code;
                        if (code == "DeviceNotRegistered") await DeactivateAsync(receipt, receipt.Outbox.Notification.RecipientUserId, cancellationToken);
                        if (IsPermanent(code)) receipt.Status = PushReceiptStatus.Failed;
                        else if (receipt.Outbox.AttemptCount < MaximumAttempts)
                        {
                            resendCode = code;
                        }
                        else receipt.Status = PushReceiptStatus.Failed;
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException)
            { receipt.LastErrorCode = "ExpoUnavailable"; }
            receipt.NextCheckAtUtc = now.AddMinutes(Math.Min(60, 5 * Math.Max(1, receipt.CheckCount)));
            receipt.LeaseId = null;
            receipt.LeaseUntilUtc = null;
            // State reset and channel retry are atomic. If a sender owns the channel,
            // keep this receipt accepted and retry polling instead of stranding NeedsSend.
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            if (resendCode is not null && await context.NotificationOutbox.Where(x => x.Id == receipt.OutboxId &&
                    x.Status != NotificationDeliveryStatus.Processing)
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.Status, NotificationDeliveryStatus.Retry)
                    .SetProperty(x => x.NextAttemptAtUtc, Backoff(receipt.Outbox.AttemptCount))
                    .SetProperty(x => x.LastErrorCode, resendCode), cancellationToken) > 0)
                receipt.Status = PushReceiptStatus.NeedsSend;
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    private Task<int> FinishAsync(NotificationOutbox item, Guid lease, NotificationDeliveryStatus status, string? error, CancellationToken cancellationToken) =>
        context.NotificationOutbox.Where(x => x.Id == item.Id && x.LeaseId == lease)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.Status, status).SetProperty(x => x.LastErrorCode, error)
                .SetProperty(x => x.CompletedAtUtc, clock.GetUtcNow().UtcDateTime)
                .SetProperty(x => x.LeaseId, (Guid?)null).SetProperty(x => x.LeaseUntilUtc, (DateTime?)null), cancellationToken);

    private Task<int> RetryAsync(NotificationOutbox item, Guid lease, string error, CancellationToken cancellationToken) =>
        context.NotificationOutbox.Where(x => x.Id == item.Id && x.LeaseId == lease)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.Status,
                item.AttemptCount >= MaximumAttempts ? NotificationDeliveryStatus.Failed : NotificationDeliveryStatus.Retry)
                .SetProperty(x => x.NextAttemptAtUtc, Backoff(item.AttemptCount)).SetProperty(x => x.LastErrorCode, error)
                .SetProperty(x => x.LeaseId, (Guid?)null).SetProperty(x => x.LeaseUntilUtc, (DateTime?)null), cancellationToken);

    private DateTime Backoff(int attempt) => clock.GetUtcNow().UtcDateTime.AddSeconds(Math.Min(21600, 30 * Math.Pow(2, Math.Min(attempt, 10))) + Random.Shared.Next(5, 30));

    private async Task DeactivateAsync(NotificationPushReceipt receipt, Guid recipient, CancellationToken cancellationToken)
    {
        var device = await context.DevicePushTokens.AsNoTracking().SingleOrDefaultAsync(x => x.Id == receipt.DevicePushTokenId && x.UserId == recipient, cancellationToken);
        if (device is null || Fingerprint(device.ExpoPushToken) != receipt.TokenFingerprint) return;
        await context.DevicePushTokens.Where(x => x.Id == device.Id && x.UserId == recipient && x.ExpoPushToken == device.ExpoPushToken && x.RowVersion == device.RowVersion)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.IsActive, false).SetProperty(x => x.UpdatedAt, clock.GetUtcNow().UtcDateTime), cancellationToken);
    }

    private static string Fingerprint(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static bool IsOk(JsonElement result) => result.ValueKind == JsonValueKind.Object && result.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.String && status.GetString() == "ok";
    private static string ErrorCode(JsonElement result) => result.ValueKind == JsonValueKind.Object && result.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Object &&
        details.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String && KnownErrors.Contains(error.GetString()!)
            ? error.GetString()! : "InvalidExpoResponse";
    private static bool IsPermanent(string code) => code is "DeviceNotRegistered" or "MessageTooBig" or "MismatchSenderId" or "InvalidCredentials";

    private static async Task<JsonDocument> ReadDocumentAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        // Provider responses are bounded even when a Content-Length header is absent.
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var bytes = new byte[4096];
        int count;
        while ((count = await stream.ReadAsync(bytes, cancellationToken)) != 0)
        {
            if (buffer.Length + count > 65536) throw new JsonException("Expo response exceeds the size limit.");
            buffer.Write(bytes, 0, count);
        }
        return JsonDocument.Parse(buffer.ToArray());
    }
}
