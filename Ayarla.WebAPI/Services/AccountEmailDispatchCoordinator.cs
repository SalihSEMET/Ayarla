using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.WebAPI.Services;

public sealed class AccountEmailDispatchCoordinator(AppDbContext context, AccountEmailOptions options, TimeProvider clock)
{
    public async Task<bool> TryClaimAsync(Guid id, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        if (options.Provider == AccountEmailOptions.GmailProvider)
        {
            // All processes take this SQL row lock before examining the rolling attempt log
            // or claiming an outbox row. A restart/new worker cannot reset the provider budget.
            var locked = await context.AccountEmailDeliveryStates.Where(x => x.Id == AccountEmailDeliveryState.SingletonId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, x => x.UpdatedAt), ct);
            if (locked != 1) throw new InvalidOperationException("Account email delivery state is missing. Apply the schema migration.");
            now = clock.GetUtcNow().UtcDateTime; // SQL lock acquisition can wait for another worker.
            var state = await context.AccountEmailDeliveryStates.AsNoTracking()
                .SingleAsync(x => x.Id == AccountEmailDeliveryState.SingletonId, ct);
            var cutoff = now.AddHours(-24);
            var attempts = await context.AccountEmailDeliveryAttempts.AsNoTracking()
                .Where(x => x.CreatedAt > cutoff).OrderBy(x => x.CreatedAt)
                .Select(x => x.CreatedAt).ToListAsync(ct);
            var deferredUntil = CalculateDeferredUntil(now, state.PausedUntilUtc, attempts, options);
            if (deferredUntil is not null)
            {
                await Pending(id, now).ExecuteUpdateAsync(s => s.SetProperty(x => x.NextAttemptAtUtc, deferredUntil.Value), ct);
                await transaction.CommitAsync(ct);
                return false;
            }
        }

        var claimed = await Pending(id, now).ExecuteUpdateAsync(s =>
            s.SetProperty(x => x.LeaseExpiresAtUtc, now.AddMinutes(2))
                .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1), ct);
        if (claimed == 1 && options.Provider == AccountEmailOptions.GmailProvider)
        {
            context.AccountEmailDeliveryAttempts.Add(new() { CreatedAt = now });
            await context.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return claimed == 1;
    }

    public async Task PauseProviderAsync(DateTime until, string errorCode, CancellationToken ct)
    {
        if (options.Provider != AccountEmailOptions.GmailProvider) return;
        // Keep the longest outstanding backoff if several workers fail concurrently.
        await context.AccountEmailDeliveryStates.Where(x => x.Id == AccountEmailDeliveryState.SingletonId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.PausedUntilUtc, x => x.PausedUntilUtc == null || x.PausedUntilUtc < until ? until : x.PausedUntilUtc)
                .SetProperty(x => x.LastErrorCode, errorCode), ct);
    }

    public static DateTime? CalculateDeferredUntil(DateTime now, DateTime? pausedUntil,
        IReadOnlyList<DateTime> orderedAttempts, AccountEmailOptions options)
    {
        DateTime? result = pausedUntil > now ? pausedUntil : null;
        var recent = orderedAttempts.Where(x => x > now.AddMinutes(-1)).ToArray();
        if (orderedAttempts.Count >= options.AttemptsPer24Hours)
        {
            // Wait until enough entries leave the rolling window, including after lowering a limit.
            var next = orderedAttempts[orderedAttempts.Count - options.AttemptsPer24Hours].AddHours(24);
            result = result is null || next > result ? next : result;
        }
        if (recent.Length >= options.AttemptsPerMinute)
        {
            var next = recent[recent.Length - options.AttemptsPerMinute].AddMinutes(1);
            result = result is null || next > result ? next : result;
        }
        return result;
    }

    private IQueryable<AccountEmailOutbox> Pending(Guid id, DateTime now) => context.AccountEmailOutbox.Where(x =>
        x.Id == id && x.DeliveredAtUtc == null && !x.PermanentlyFailed && x.ExpiresAtUtc > now &&
        x.NextAttemptAtUtc <= now && (x.LeaseExpiresAtUtc == null || x.LeaseExpiresAtUtc < now));
}
