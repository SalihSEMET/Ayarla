using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.Exceptions;
using Ayarla.Domain.Entities.Shared;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed partial class AccountSecurityService
{
    private const string ResetCodePurpose = "password-reset-code";
    private const string ResetChallengePurpose = "password-reset-challenge";
    private const int ResetCodeLifetimeMinutes = 10;
    private const int ResetGrantLifetimeMinutes = 10;
    private const int MaximumCodeAttempts = 5;
    private const int RecoveryResendSeconds = 120;
    private const string InvalidResetCode = "Kod geçersiz, kullanılmış veya süresi dolmuş. Yeni kod isteyerek tekrar dene.";

    // Called only for a newly added user, before its registration transaction is saved.
    public void QueueInitialEmailVerification(AppUser user)
    {
        if (user.EmailVerifiedAtUtc is not null) return;
        var token = NewToken();
        context.AccountSecurityTokens.Add(new()
        {
            UserId = user.Id, Purpose = "verify-email", TokenHash = Hash(token),
            SecurityRevision = user.SecurityRevision, CreatedAt = Now, ExpiresAtUtc = Now.AddHours(24)
        });
        email.Enqueue(user.Email, "verify-email", token);
    }

    public async Task<PasswordResetCodeRequestDto> RequestPasswordResetCodeAsync(string emailAddress, CancellationToken ct)
    {
        var started = clock.GetTimestamp();
        // Real and dummy IDs have equal-size protected payloads and fresh randomized ciphertexts.
        // Do not return/reuse raw IDs: repeat requests could disclose that an account exists.
        var response = new PasswordResetCodeRequestDto(
            "Bu e-posta ile kayıtlı uygun bir hesap varsa sıfırlama kodu gönderilecek. Gelen kutunu ve spam klasörünü kontrol et.",
            ProtectChallenge(Guid.NewGuid()), RecoveryResendSeconds);
        try
        {
            var normalized = emailAddress.Trim().ToUpperInvariant();
            var candidate = await context.Users.AsNoTracking().SingleOrDefaultAsync(x => x.NormalizedEmail == normalized, ct);
            if (candidate is null) return response;
            await using var tx = await context.Database.BeginTransactionAsync(ct);
            var user = await LockUserAsync(candidate.Id, ct);
            var recent = await context.AccountSecurityTokens.AsNoTracking()
                .Where(x => x.UserId == user.Id && x.Purpose == ResetCodePurpose &&
                    x.CreatedAt > Now.AddSeconds(-RecoveryResendSeconds))
                .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
            if (recent is not null)
                return recent.ConsumedAtUtc is null && recent.ExpiresAtUtc > Now && recent.SecurityRevision == user.SecurityRevision
                    ? response with { ChallengeId = ProtectChallenge(recent.Id) } : response;

            // Resending invalidates old codes AND any reset-only grant obtained from them.
            await context.AccountSecurityTokens.Where(x => x.UserId == user.Id &&
                    (x.Purpose == ResetCodePurpose || x.Purpose == "reset-password") && x.ConsumedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConsumedAtUtc, Now)
                    .SetProperty(x => x.ProtectedChallengeKey, (string?)null), ct);
            var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            var key = RandomNumberGenerator.GetBytes(32);
            var record = AccountSecurityToken.CreatePasswordResetChallenge(Guid.NewGuid());
            record.UserId = user.Id;
            record.SecurityRevision = user.SecurityRevision;
            record.CreatedAt = Now;
            record.ExpiresAtUtc = Now.AddMinutes(ResetCodeLifetimeMinutes);
            try
            {
                // No fast, unkeyed six-digit hash: a DB-only leak cannot brute-force this protected per-code key.
                record.TokenHash = Convert.ToHexString(CodeMac(key, record, code));
                record.ProtectedChallengeKey = protector.Protect(ResetCodePurpose, Convert.ToHexString(key));
            }
            finally { CryptographicOperations.ZeroMemory(key); }
            context.AccountSecurityTokens.Add(record);
            email.Enqueue(user.Email, ResetCodePurpose, code);
            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return response with { ChallengeId = ProtectChallenge(record.Id) };
        }
        finally { await PadRecoveryResponseAsync(started, ct); }
    }

    public async Task<PasswordResetGrantDto> VerifyPasswordResetCodeAsync(VerifyPasswordResetCodeDto request, CancellationToken ct)
    {
        var started = clock.GetTimestamp();
        try
        {
            if (request.Code.Length != 6 || request.Code.Any(c => c is < '0' or > '9'))
                throw new RequestValidationException(InvalidResetCode);
            var challengeId = ReadChallenge(request.ChallengeId);
            var candidate = await context.AccountSecurityTokens.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == challengeId && x.Purpose == ResetCodePurpose, ct)
                ?? throw new RequestValidationException(InvalidResetCode);
            await using var tx = await context.Database.BeginTransactionAsync(ct);
            var user = await LockUserAsync(candidate.UserId, ct);
            var record = await context.AccountSecurityTokens.SingleAsync(x => x.Id == candidate.Id, ct);
            await context.Entry(record).ReloadAsync(ct);
            if (record.ConsumedAtUtc is not null || record.ExpiresAtUtc <= Now ||
                record.SecurityRevision != user.SecurityRevision || record.FailedAttemptCount >= MaximumCodeAttempts)
                throw new RequestValidationException(InvalidResetCode);
            if (!MatchesCode(record, request.Code))
            {
                record.FailedAttemptCount++;
                if (record.FailedAttemptCount >= MaximumCodeAttempts)
                {
                    record.ConsumedAtUtc = Now;
                    record.ProtectedChallengeKey = null;
                }
                // Commit the attempt before throwing; a rollback would allow unlimited guesses.
                await context.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                throw new RequestValidationException(InvalidResetCode);
            }
            record.ConsumedAtUtc = Now;
            record.ProtectedChallengeKey = null;
            var grant = NewToken();
            context.AccountSecurityTokens.Add(new()
            {
                UserId = user.Id, Purpose = "reset-password", TokenHash = Hash(grant),
                SecurityRevision = user.SecurityRevision, CreatedAt = Now, ExpiresAtUtc = Now.AddMinutes(ResetGrantLifetimeMinutes)
            });
            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            // This is a reset-only capability, never an access/refresh/login/MFA token.
            return new(grant, ResetGrantLifetimeMinutes * 60);
        }
        finally { await PadRecoveryResponseAsync(started, ct); }
    }

    private static byte[] CodeMac(byte[] key, AccountSecurityToken record, string code) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{ResetCodePurpose}:{record.UserId:N}:{record.Id:N}:{code}"));

    private string ProtectChallenge(Guid id) => protector.Protect(ResetChallengePurpose, id.ToString("N"));

    private Guid ReadChallenge(string challenge)
    {
        try
        {
            if (Guid.TryParseExact(protector.Unprotect(ResetChallengePurpose, challenge), "N", out var id) && id != Guid.Empty)
                return id;
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException or ArgumentException)
        { /* Do not expose protection errors or distinguish absent from expired challenges. */ }
        throw new RequestValidationException(InvalidResetCode);
    }

    private bool MatchesCode(AccountSecurityToken record, string code)
    {
        if (record.ProtectedChallengeKey is null) return false;
        byte[]? key = null;
        try
        {
            key = Convert.FromHexString(protector.Unprotect(ResetCodePurpose, record.ProtectedChallengeKey));
            return CryptographicOperations.FixedTimeEquals(CodeMac(key, record, code), Convert.FromHexString(record.TokenHash));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        { return false; }
        finally { if (key is not null) CryptographicOperations.ZeroMemory(key); }
    }

    private async Task PadRecoveryResponseAsync(long started, CancellationToken ct)
    {
        var remaining = TimeSpan.FromMilliseconds(500) - clock.GetElapsedTime(started);
        if (remaining > TimeSpan.Zero) await Task.Delay(remaining, clock, ct);
    }
}
