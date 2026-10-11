using System.Security.Cryptography;
using System.Text;
using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Authentication;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using OtpNet;

namespace Ayarla.Infrastructure.Services;

public sealed partial class AccountSecurityService(AppDbContext context, TimeProvider clock,
    ISecuritySecretProtector protector, IAccountEmailQueue email,
    BusinessOwnerAccessOptions? businessOwnerAccessOptions = null) : IAccountSecurityService
{
    private const string InvalidCredentials = "E-posta, parola veya güvenlik kodu geçersiz. Daha sonra tekrar dene.";
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    internal static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    internal static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    // Always take the user lock first. Row reload prevents stale tracked security state.
    private async Task<AppUser> LockUserAsync(Guid userId, CancellationToken ct)
    {
        var count = await context.Users.Where(x => x.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SecurityRevision, x => x.SecurityRevision), ct);
        if (count != 1) throw new AuthenticationFailedException(InvalidCredentials);
        var user = await context.Users.SingleAsync(x => x.Id == userId, ct);
        await context.Entry(user).ReloadAsync(ct);
        return user;
    }

    public async Task<bool> VerifyLoginAsync(AppUser candidate, string password, string? mfaCode, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var user = await LockUserAsync(candidate.Id, ct);
        var valid = user.LockedUntilUtc is not { } until || until <= Now;
        valid = valid && BCrypt.Net.BCrypt.Verify(password, user.PasswordHash);
        if (valid && user.ProtectedMfaSecret is not null)
            valid = await ConsumeMfaProofAsync(user, mfaCode, ct);
        if (!valid)
        {
            if (user.LockedUntilUtc is null || user.LockedUntilUtc <= Now)
            {
                user.FailedLoginCount++;
                if (user.FailedLoginCount >= 5)
                {
                    user.LockedUntilUtc = Now.AddMinutes(15);
                    user.FailedLoginCount = 0;
                }
            }
            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            throw new AuthenticationFailedException(InvalidCredentials);
        }
        user.FailedLoginCount = 0;
        user.LockedUntilUtc = null;
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return user.ProtectedMfaSecret is not null;
    }

    public async Task EnsureSessionAsync(AuthSession session, AppUser user, CancellationToken ct)
    {
        if (session.SecurityRevision != user.SecurityRevision ||
            await context.RevokedSessionFamilies.AnyAsync(x => x.FamilyId == session.FamilyId, ct))
            throw new AuthenticationFailedException("Oturum kapatıldı. Yeniden giriş yap.");
    }

    public async Task<T> ExecuteSessionRefreshAsync<T>(AuthSession session,
        Func<CancellationToken, Task<T>> refresh, CancellationToken ct)
    {
        // Match password reset / family revocation: user first, sessions second. An insert's
        // user FK check must not deadlock with reset holding the user and updating sessions.
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        await LockUserAsync(session.UserId, ct);
        // The initial token lookup happened before the lock; another refresh/reset may have won.
        await context.Entry(session).ReloadAsync(ct);
        try
        {
            var result = await refresh(ct);
            await tx.CommitAsync(ct);
            return result;
        }
        catch (AuthenticationFailedException)
        {
            // Expired-token and reuse paths deliberately save revocations before rejecting.
            // Rolling those back would make a rejected refresh usable again.
            await tx.CommitAsync(ct);
            throw;
        }
    }

    public async Task<AuthSession> GetActiveFamilyAsync(Guid userId, Guid familyId, CancellationToken ct) =>
        await context.AuthSessions.Where(x => x.UserId == userId && x.FamilyId == familyId &&
            x.RevokedAtUtc == null && x.ExpiresAtUtc > Now).OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct)
        ?? throw new AuthenticationFailedException("Oturum kapatıldı. Yeniden giriş yap.");

    public async Task<AccountSecurityDto> GetAccountAsync(Guid userId, CancellationToken ct)
    {
        var user = await context.Users.AsNoTracking().SingleAsync(x => x.Id == userId, ct);
        var requireOwnerAssurance = businessOwnerAccessOptions?.RequiresAssurance(true, false) ?? true;
        var requireAdminAssurance = businessOwnerAccessOptions?.RequiresAssurance(false, true) ?? true;
        var privileged = await context.UserRoleAssignments.AnyAsync(x => x.UserId == userId &&
            ((requireAdminAssurance && x.Role == UserRole.SuperAdmin) || (requireOwnerAssurance && x.Role == UserRole.BusinessOwner)), ct);
        return new(user.Email, user.EmailVerifiedAtUtc is not null, user.ProtectedMfaSecret is not null, privileged);
    }

    public async Task RequestTokenAsync(string emailAddress, string purpose, CancellationToken ct)
    {
        if (purpose is not ("verify-email" or "reset-password"))
            throw new ArgumentException("Unsupported account token purpose.", nameof(purpose));
        // Asynchronous outbox + a minimum response duration reduce enumeration timing differences.
        var started = clock.GetTimestamp();
        try
        {
            var normalized = emailAddress.Trim().ToUpperInvariant();
            var candidate = await context.Users.AsNoTracking().SingleOrDefaultAsync(x => x.NormalizedEmail == normalized, ct);
            if (candidate is null) return;
            await using var tx = await context.Database.BeginTransactionAsync(ct);
            var user = await LockUserAsync(candidate.Id, ct);
            if (purpose == "verify-email" && user.EmailVerifiedAtUtc is not null) return;
            if (await context.AccountSecurityTokens.AnyAsync(x => x.UserId == user.Id &&
                    x.Purpose == purpose && x.CreatedAt > Now.AddMinutes(-2), ct)) return;
            await context.AccountSecurityTokens.Where(x => x.UserId == user.Id && x.Purpose == purpose && x.ConsumedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConsumedAtUtc, Now)
                    .SetProperty(x => x.ProtectedChallengeKey, (string?)null), ct);
            var token = NewToken();
            context.AccountSecurityTokens.Add(new()
            {
                UserId = user.Id, Purpose = purpose, TokenHash = Hash(token), SecurityRevision = user.SecurityRevision,
                CreatedAt = Now, ExpiresAtUtc = Now.AddMinutes(purpose == "verify-email" ? 1440 : 30)
            });
            email.Enqueue(user.Email, purpose, token);
            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        finally
        {
            var remaining = TimeSpan.FromMilliseconds(500) - clock.GetElapsedTime(started);
            if (remaining > TimeSpan.Zero) await Task.Delay(remaining, clock, ct);
        }
    }

    public async Task ConsumeTokenAsync(string token, string purpose, string? newPassword, CancellationToken ct)
    {
        if (purpose is not ("verify-email" or "reset-password"))
            throw new ArgumentException("Unsupported account token purpose.", nameof(purpose));
        if (purpose == "reset-password" && (newPassword is null || newPassword.Length is < 10 or > 200))
            throw new RequestValidationException("Parola 10–200 karakter olmalı.");
        var hash = Hash(token);
        var candidate = await context.AccountSecurityTokens.AsNoTracking()
            .SingleOrDefaultAsync(x => x.TokenHash == hash && x.Purpose == purpose, ct)
            ?? throw new RequestValidationException("Bağlantı geçersiz veya süresi dolmuş.");
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var user = await LockUserAsync(candidate.UserId, ct);
        var record = await context.AccountSecurityTokens.SingleAsync(x => x.Id == candidate.Id, ct);
        await context.Entry(record).ReloadAsync(ct);
        if (record.ConsumedAtUtc is not null || record.ExpiresAtUtc <= Now || record.SecurityRevision != user.SecurityRevision)
            throw new RequestValidationException("Bağlantı geçersiz veya süresi dolmuş.");
        record.ConsumedAtUtc = Now;
        record.ProtectedChallengeKey = null;
        if (purpose == "verify-email") user.EmailVerifiedAtUtc = Now;
        else
        {
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword!);
            user.EmailVerifiedAtUtc ??= Now; // Recovery also proves possession of the registered mailbox.
            user.FailedLoginCount = 0;
            user.LockedUntilUtc = null;
            await InvalidateAllAsync(user, ct, record.Id);
            email.Enqueue(user.Email, "password-changed");
        }
        Audit(user.Id, user.Id, purpose, "Account link consumed.");
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordDto request, CancellationToken ct)
    {
        var candidate = await context.Users.SingleAsync(x => x.Id == userId, ct);
        await VerifyLoginAsync(candidate, request.CurrentPassword, request.MfaCode, ct);
        var provedRevision = candidate.SecurityRevision;
        // Credentials can change between proof and mutation: repeat the password check under the mutation lock.
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var user = await LockUserAsync(userId, ct);
        if (user.SecurityRevision != provedRevision || !BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
            throw new AuthenticationFailedException(InvalidCredentials);
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        await InvalidateAllAsync(user, ct);
        email.Enqueue(user.Email, "password-changed");
        Audit(userId, userId, "password-change", "Account holder changed password; sessions revoked.");
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<AccountSessionDto>> GetSessionsAsync(Guid userId, Guid currentFamily, CancellationToken ct)
    {
        var revision = await context.Users.Where(x => x.Id == userId).Select(x => x.SecurityRevision).SingleAsync(ct);
        var active = await context.AuthSessions.AsNoTracking().Where(x => x.UserId == userId &&
                x.RevokedAtUtc == null && x.ExpiresAtUtc > Now && x.SecurityRevision == revision &&
                !context.RevokedSessionFamilies.Any(r => r.FamilyId == x.FamilyId))
            .OrderByDescending(x => x.CreatedAt).Take(200).ToListAsync(ct);
        return active.GroupBy(x => x.FamilyId).Select(group =>
        {
            var latest = group.OrderByDescending(x => x.CreatedAt).First();
            return new AccountSessionDto(group.Key, latest.TenantId, group.Min(x => x.CreatedAt),
                latest.ExpiresAtUtc, group.Key == currentFamily, latest.MfaVerified);
        }).ToArray();
    }

    public async Task RevokeFamilyAsync(Guid userId, Guid familyId, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        await LockUserAsync(userId, ct);
        if (!await context.AuthSessions.AnyAsync(x => x.UserId == userId && x.FamilyId == familyId, ct))
            throw new ResourceNotFoundException("Oturum bulunamadı.");
        if (!await context.RevokedSessionFamilies.AnyAsync(x => x.FamilyId == familyId, ct))
            context.RevokedSessionFamilies.Add(new() { UserId = userId, FamilyId = familyId, CreatedAt = Now });
        await context.AuthSessions.Where(x => x.UserId == userId && x.FamilyId == familyId && x.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAtUtc, Now)
                .SetProperty(x => x.RevocationReason, "Device signed out"), ct);
        Audit(userId, familyId, "session-revoke", "Account holder signed out a session family.");
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task RevokeAllAsync(Guid userId, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var user = await LockUserAsync(userId, ct);
        await InvalidateAllAsync(user, ct);
        Audit(userId, userId, "sessions-revoke-all", "Account holder signed out all sessions.");
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task InvalidateAllAsync(AppUser user, CancellationToken ct, Guid? consumedTokenId = null)
    {
        user.SecurityRevision++;
        await context.AuthSessions.Where(x => x.UserId == user.Id && x.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAtUtc, Now)
                .SetProperty(x => x.RevocationReason, "Security state changed"), ct);
        await context.AccountSecurityTokens.Where(x => x.UserId == user.Id && x.Purpose != "mfa-recovery" &&
                x.ConsumedAtUtc == null && (consumedTokenId == null || x.Id != consumedTokenId))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConsumedAtUtc, Now)
                .SetProperty(x => x.ProtectedChallengeKey, (string?)null), ct);
    }

    public async Task<MfaEnrollmentDto> BeginMfaAsync(Guid userId, MfaProofDto proof, CancellationToken ct)
    {
        var candidate = await context.Users.SingleAsync(x => x.Id == userId, ct);
        await VerifyLoginAsync(candidate, proof.Password, proof.Code, ct);
        var provedRevision = candidate.SecurityRevision;
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var user = await LockUserAsync(userId, ct);
        if (user.SecurityRevision != provedRevision) throw new ConflictException("Hesap değişti; yeniden dene.");
        var secret = Base32Encoding.ToString(KeyGeneration.GenerateRandomKey(20));
        user.ProtectedPendingMfaSecret = protector.Protect("mfa", secret);
        user.PendingMfaExpiresAtUtc = Now.AddMinutes(10);
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(secret, new OtpUri(OtpType.Totp, secret, user.Email, "Ayarla").ToString());
    }

    public async Task<IReadOnlyList<string>> ConfirmMfaAsync(Guid userId, string code, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        var user = await LockUserAsync(userId, ct);
        if (user.ProtectedPendingMfaSecret is null || user.PendingMfaExpiresAtUtc <= Now ||
            !new Totp(Base32Encoding.ToBytes(protector.Unprotect("mfa", user.ProtectedPendingMfaSecret)))
                .VerifyTotp(Now, code, out var window, VerificationWindow.RfcSpecifiedNetworkDelay))
            throw new RequestValidationException("Güvenlik kodu geçersiz veya kurulum süresi dolmuş.");
        user.ProtectedMfaSecret = user.ProtectedPendingMfaSecret;
        user.ProtectedPendingMfaSecret = null;
        user.PendingMfaExpiresAtUtc = null;
        user.LastMfaTimeWindow = window;
        await InvalidateAllAsync(user, ct);
        await context.AccountSecurityTokens.Where(x => x.UserId == userId && x.Purpose == "mfa-recovery" && x.ConsumedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConsumedAtUtc, Now), ct);
        var codes = Enumerable.Range(0, 10).Select(_ => NewToken()).ToArray();
        context.AccountSecurityTokens.AddRange(codes.Select(value => new AccountSecurityToken
        {
            UserId = userId, Purpose = "mfa-recovery", TokenHash = Hash(value), SecurityRevision = -1,
            ExpiresAtUtc = Now.AddYears(10), CreatedAt = Now
        }));
        email.Enqueue(user.Email, "mfa-changed");
        Audit(userId, userId, "mfa-enroll", "Authenticator enrolled; previous sessions and recovery codes revoked.");
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return codes;
    }

    private async Task<bool> ConsumeMfaProofAsync(AppUser user, string? code, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        if (code.Length == 64)
        {
            var hash = Hash(code.Trim().ToUpperInvariant());
            var recovery = await context.AccountSecurityTokens.SingleOrDefaultAsync(x => x.UserId == user.Id &&
                x.Purpose == "mfa-recovery" && x.TokenHash == hash && x.ConsumedAtUtc == null && x.ExpiresAtUtc > Now, ct);
            if (recovery is null) return false;
            recovery.ConsumedAtUtc = Now;
            Audit(user.Id, user.Id, "mfa-recovery-use", "Single-use recovery code consumed.");
            return true;
        }
        if (code.Length != 6 || code.Any(x => !char.IsAsciiDigit(x))) return false;
        var totp = new Totp(Base32Encoding.ToBytes(protector.Unprotect("mfa", user.ProtectedMfaSecret!)));
        if (!totp.VerifyTotp(Now, code, out var window, VerificationWindow.RfcSpecifiedNetworkDelay) ||
            window <= user.LastMfaTimeWindow) return false;
        user.LastMfaTimeWindow = window;
        return true;
    }

    private void Audit(Guid actor, Guid target, string action, string reason) =>
        context.TrustAuditEvents.Add(new() { ActorUserId = actor, TargetId = target, Action = action, Reason = reason, CreatedAt = Now });
}
