using System.Text.Json;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.WebAPI.Services;

public sealed record AccountEmailMessage(string Recipient, string Subject, string Body);

public interface IAccountEmailTransport
{
    Task DeliverAsync(Guid messageId, AccountEmailMessage message, CancellationToken ct);
}

public sealed class DevelopmentEmailSink(IWebHostEnvironment environment) : IAccountEmailTransport
{
    public async Task DeliverAsync(Guid messageId, AccountEmailMessage message, CancellationToken ct)
    {
        if (!environment.IsDevelopment()) throw new InvalidOperationException("Development email is forbidden outside Development.");
        // No public endpoint and no token logging. Idempotent file name survives dispatcher retries.
        var directory = Path.Combine(environment.ContentRootPath, "App_Data", "mail");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, $"{messageId:N}.json"),
            JsonSerializer.Serialize(message), ct);
    }
}

public sealed class AccountEmailQueue(AppDbContext context, ISecuritySecretProtector protector,
    AccountEmailOptions options, TimeProvider clock) : IAccountEmailQueue
{
    public void Enqueue(string recipient, string template, string? token = null)
    {
        var baseUrl = options.ClientBaseUrl; // Validated once at startup, shared with the transport.
        var link = $"{baseUrl.TrimEnd('/')}/account-link?purpose={Uri.EscapeDataString(template)}&token={Uri.EscapeDataString(token ?? string.Empty)}";
        var message = template switch
        {
            "employee-invitation" => new AccountEmailMessage(recipient, "Ayarla çalışan daveti", $"İşletme davetini Ayarla hesabına giriş yaparak incele: {baseUrl.TrimEnd('/')}/trust-center?invitationToken={Uri.EscapeDataString(token ?? string.Empty)}\nDavet 24 saat geçerlidir. Kabul etmeden üyelik oluşturulmaz."),
            "verify-email" => new AccountEmailMessage(recipient, "Ayarla e-posta doğrulaması", $"E-posta adresini doğrula: {link}\nBağlantı 24 saat içinde kullanılmalıdır."),
            "reset-password" => new AccountEmailMessage(recipient, "Ayarla parola sıfırlama", $"Parolanı sıfırla: {link}\nBağlantı 30 dakika içinde kullanılmalıdır. Bu isteği sen yapmadıysan yok say."),
            "password-changed" => new AccountEmailMessage(recipient, "Ayarla parolan değişti", "Hesap parolan değiştirildi ve önceki oturumlar kapatıldı. Bu işlem sana ait değilse hesabını kurtar ve destek ekibine ulaş."),
            "mfa-changed" => new AccountEmailMessage(recipient, "Ayarla güvenlik yöntemin değişti", "Doğrulayıcı uygulama kuruldu ve eski oturumlar kapatıldı. Bu işlem sana ait değilse destek ekibine ulaş."),
            _ => throw new ArgumentException("Unknown account email template.", nameof(template))
        };
        var now = clock.GetUtcNow().UtcDateTime;
        context.AccountEmailOutbox.Add(new()
        {
            ProtectedPayload = protector.Protect("email-outbox", JsonSerializer.Serialize(message)),
            Template = template, CreatedAt = now, NextAttemptAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(template == "reset-password" ? 30 : 1440)
        });
    }
}

public sealed class AccountEmailDispatcher(AppDbContext context, ISecuritySecretProtector protector,
    IAccountEmailTransport transport, AccountEmailOptions options, AccountEmailDispatchCoordinator coordinator,
    TimeProvider clock, ILogger<AccountEmailDispatcher> logger)
{
    public async Task ProcessAsync(CancellationToken ct)
    {
        // Pausing the provider does not claim messages or consume their retry budget.
        if (!options.DeliveryEnabled) return;
        var now = clock.GetUtcNow().UtcDateTime;
        var ids = await context.AccountEmailOutbox.AsNoTracking().Where(x =>
                x.DeliveredAtUtc == null && !x.PermanentlyFailed && x.ExpiresAtUtc > now && x.NextAttemptAtUtc <= now &&
                (x.LeaseExpiresAtUtc == null || x.LeaseExpiresAtUtc < now))
            .OrderBy(x => x.NextAttemptAtUtc).Select(x => x.Id).Take(25).ToListAsync(ct);
        foreach (var id in ids)
        {
            if (!await coordinator.TryClaimAsync(id, ct)) continue;
            var item = await context.AccountEmailOutbox.SingleAsync(x => x.Id == id, ct);
            try
            {
                var payload = JsonSerializer.Deserialize<AccountEmailMessage>(protector.Unprotect("email-outbox", item.ProtectedPayload))
                    ?? throw new InvalidOperationException("Invalid protected email payload.");
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(20));
                await transport.DeliverAsync(item.Id, payload, timeout.Token);
                // SMTP acceptance, NOT proof that the recipient's inbox received the mail.
                item.DeliveredAtUtc = clock.GetUtcNow().UtcDateTime;
                item.ProtectedPayload = string.Empty; // Do not retain delivered recovery links.
                item.LastErrorCode = null;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (AccountEmailDeliveryException exception)
            {
                item.LastErrorCode = exception.ErrorCode;
                item.PermanentlyFailed = exception.Permanent || item.AttemptCount >= 8;
                item.NextAttemptAtUtc = clock.GetUtcNow().UtcDateTime.Add(
                    exception.ProviderPause ?? TimeSpan.FromMinutes(Math.Min(120, Math.Pow(2, item.AttemptCount))));
                if (exception.ProviderPause is not null)
                    await coordinator.PauseProviderAsync(item.NextAttemptAtUtc, exception.ErrorCode, ct);
                logger.LogWarning("Account email {MessageId} delivery failed ({ErrorCode}).", item.Id, item.LastErrorCode);
            }
            catch (Exception exception)
            {
                // Provider exceptions may contain personal data. Persist/log only a classification.
                item.LastErrorCode = exception is OperationCanceledException ? "delivery-timeout" : "delivery-failed";
                item.PermanentlyFailed = item.AttemptCount >= 8;
                item.NextAttemptAtUtc = clock.GetUtcNow().UtcDateTime.AddMinutes(Math.Min(120, Math.Pow(2, item.AttemptCount)));
                logger.LogWarning("Account email {MessageId} delivery failed ({ErrorCode}).", item.Id, item.LastErrorCode);
            }
            if (item.PermanentlyFailed) item.ProtectedPayload = string.Empty;
            item.LeaseExpiresAtUtc = null;
            await context.SaveChangesAsync(ct);
        }
    }
}

// Separate from delivery so paused providers still discard expired recovery-link payloads.
// Active leases are left alone; their content is cleared after completion or lease expiry.
public sealed class AccountEmailRetentionJob(AppDbContext context, TimeProvider clock)
{
    public async Task ProcessAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await context.AccountEmailDeliveryAttempts.Where(x => x.CreatedAt < now.AddHours(-48)).ExecuteDeleteAsync(ct);
        await context.AccountEmailOutbox.Where(x => x.DeliveredAtUtc == null && x.ExpiresAtUtc <= now &&
                !x.PermanentlyFailed && (x.LeaseExpiresAtUtc == null || x.LeaseExpiresAtUtc < now))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PermanentlyFailed, true)
                .SetProperty(x => x.ProtectedPayload, string.Empty).SetProperty(x => x.LastErrorCode, "expired"), ct);
    }
}
