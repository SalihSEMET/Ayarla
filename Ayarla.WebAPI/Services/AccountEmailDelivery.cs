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
    IConfiguration configuration, IWebHostEnvironment environment, TimeProvider clock) : IAccountEmailQueue
{
    public void Enqueue(string recipient, string template, string? token = null)
    {
        var baseUrl = configuration["AccountEmail:ClientBaseUrl"] ??
            (environment.IsDevelopment() ? "http://localhost:8081" : string.Empty);
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && !(environment.IsDevelopment() && uri.IsLoopback && uri.Scheme == "http")) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidOperationException("AccountEmail:ClientBaseUrl must be a trusted HTTPS URL (localhost HTTP in Development only).");
        var link = $"{baseUrl.TrimEnd('/')}/account-link?purpose={Uri.EscapeDataString(template)}&token={Uri.EscapeDataString(token ?? string.Empty)}";
        var message = template switch
        {
            "verify-email" => new AccountEmailMessage(recipient, "Ayarla e-posta doğrulaması", $"E-posta adresini doğrula: {link}\nBağlantı 24 saat içinde kullanılmalıdır."),
            "reset-password" => new AccountEmailMessage(recipient, "Ayarla parola sıfırlama", $"Parolanı sıfırla: {link}\nBağlantı 30 dakika içinde kullanılmalıdır. Bu isteği sen yapmadıysan yok say."),
            "password-changed" => new AccountEmailMessage(recipient, "Ayarla parolan değişti", "Hesap parolan değiştirildi ve önceki oturumlar kapatıldı. Bu işlem sana ait değilse hesabını kurtar ve destek ekibine ulaş."),
            "mfa-changed" => new AccountEmailMessage(recipient, "Ayarla güvenlik yöntemin değişti", "Doğrulayıcı uygulama kuruldu ve eski oturumlar kapatıldı. Bu işlem sana ait değilse destek ekibine ulaş."),
            _ => throw new ArgumentException("Unknown account email template.", nameof(template))
        };
        context.AccountEmailOutbox.Add(new()
        {
            ProtectedPayload = protector.Protect("email-outbox", JsonSerializer.Serialize(message)),
            Template = template, CreatedAt = clock.GetUtcNow().UtcDateTime, NextAttemptAtUtc = clock.GetUtcNow().UtcDateTime,
            ExpiresAtUtc = clock.GetUtcNow().UtcDateTime.AddMinutes(template == "reset-password" ? 30 : 1440)
        });
    }
}

public sealed class AccountEmailDispatcher(AppDbContext context, ISecuritySecretProtector protector,
    IAccountEmailTransport transport, TimeProvider clock, ILogger<AccountEmailDispatcher> logger)
{
    public async Task ProcessAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await context.AccountEmailOutbox.Where(x => x.DeliveredAtUtc == null && x.ExpiresAtUtc <= now && !x.PermanentlyFailed)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PermanentlyFailed, true)
                .SetProperty(x => x.ProtectedPayload, string.Empty).SetProperty(x => x.LastErrorCode, "expired"), ct);
        var ids = await context.AccountEmailOutbox.AsNoTracking().Where(x =>
                x.DeliveredAtUtc == null && !x.PermanentlyFailed && x.NextAttemptAtUtc <= now &&
                (x.LeaseExpiresAtUtc == null || x.LeaseExpiresAtUtc < now))
            .OrderBy(x => x.NextAttemptAtUtc).Select(x => x.Id).Take(25).ToListAsync(ct);
        foreach (var id in ids)
        {
            var lease = clock.GetUtcNow().UtcDateTime.AddMinutes(2);
            var claimed = await context.AccountEmailOutbox.Where(x => x.Id == id && x.DeliveredAtUtc == null &&
                    !x.PermanentlyFailed && x.ExpiresAtUtc > now && x.NextAttemptAtUtc <= now &&
                    (x.LeaseExpiresAtUtc == null || x.LeaseExpiresAtUtc < now))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseExpiresAtUtc, lease)
                    .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1), ct);
            if (claimed == 0) continue;
            var item = await context.AccountEmailOutbox.SingleAsync(x => x.Id == id, ct);
            try
            {
                var payload = JsonSerializer.Deserialize<AccountEmailMessage>(protector.Unprotect("email-outbox", item.ProtectedPayload))
                    ?? throw new InvalidOperationException("Invalid protected email payload.");
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(20));
                await transport.DeliverAsync(item.Id, payload, timeout.Token);
                item.DeliveredAtUtc = clock.GetUtcNow().UtcDateTime;
                item.ProtectedPayload = string.Empty; // Do not retain delivered recovery links.
                item.LastErrorCode = null;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception exception)
            {
                // Provider exceptions may contain personal data. Persist/log only a classification.
                item.LastErrorCode = exception is OperationCanceledException ? "delivery-timeout" : "delivery-failed";
                item.PermanentlyFailed = item.AttemptCount >= 8;
                item.NextAttemptAtUtc = clock.GetUtcNow().UtcDateTime.AddMinutes(Math.Min(120, Math.Pow(2, item.AttemptCount)));
                logger.LogWarning("Account email {MessageId} delivery failed ({ErrorCode}).", item.Id, item.LastErrorCode);
            }
            item.LeaseExpiresAtUtc = null;
            await context.SaveChangesAsync(ct);
        }
    }
}
