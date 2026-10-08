using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.DTOs.Business;
using Ayarla.Application.DTOs.Employee;
using Ayarla.Application.DTOs.Trust;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.Auth;
using Ayarla.Application.Models.BusinessLocation;
using Ayarla.Application.Models.Chat;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Authentication;
using Ayarla.Infrastructure.Persistence;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Persistence.Repositories;
using Ayarla.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using NetTopologySuite.Geometries;
using OtpNet;

namespace Ayarla.Infrastructure.Tests.Trust;

// Specifications for automatic CI / the user-authorized final test phase. Not run during development.
public sealed class SqlServerTrustLifecycleTests
{
    private const string Password = "StrongPassword123!";
    private static readonly DateTimeOffset Start = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Registration_stages_verification_with_the_account_and_first_session()
    {
        await using var fixture = await Fixture.CreateAsync();
        var queue = new CapturingEmail();
        await using var db = fixture.Context();
        var auth = new AuthService(new IdentityRepository(db), new TestJwt(fixture.Clock), new RefreshTokenProvider(),
            new JwtOptions { AccessTokenExpiryMinutes = 15, RefreshTokenExpiryDays = 30 }, fixture.Clock,
            new NoPush(), Security(db, fixture.Clock, queue));
        var response = await auth.RegisterAsync(new RegisterDto
        {
            FirstName = "Email", LastName = "Registration", Email = "registration@example.test", Password = Password
        });
        var record = await db.AccountSecurityTokens.SingleAsync(x => x.UserId == response.UserId);
        Assert.Equal("verify-email", record.Purpose);
        Assert.Equal(Start.UtcDateTime.AddHours(24), record.ExpiresAtUtc);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(queue.Token!))), record.TokenHash);
        Assert.False(response.EmailVerified);
        Assert.Single(await db.AuthSessions.Where(x => x.UserId == response.UserId).ToListAsync());
        Assert.Equal("verify-email", Assert.Single(queue.Messages).Template);
    }

    [SqlServerFact]
    public async Task Recovery_request_is_generic_and_cooldown_does_not_reveal_or_duplicate_a_challenge()
    {
        await using var fixture = await Fixture.CreateAsync();
        var queue = new CapturingEmail();
        await using var db = fixture.Context();
        var security = Security(db, fixture.Clock, queue);
        var real = await security.RequestPasswordResetCodeAsync("customer@example.test", default);
        var absent = await security.RequestPasswordResetCodeAsync("absent@example.test", default);
        var repeat = await security.RequestPasswordResetCodeAsync("customer@example.test", default);
        Assert.Equal(real.Message, absent.Message);
        Assert.Equal(real.ResendAfterSeconds, absent.ResendAfterSeconds);
        Assert.NotEqual(real.ChallengeId, repeat.ChallengeId);
        Assert.Equal(real.ChallengeId.Length, absent.ChallengeId.Length);
        var record = await db.AccountSecurityTokens.SingleAsync(x => x.Purpose == "password-reset-code");
        Assert.Equal(record.Id, Guid.ParseExact(new TestProtector().Unprotect("password-reset-challenge", real.ChallengeId), "N"));
        Assert.Equal(64, record.TokenHash.Length);
        Assert.NotEqual(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(queue.Token!))), record.TokenHash);
        Assert.NotNull(record.ProtectedChallengeKey);
        Assert.Equal("password-reset-code", Assert.Single(queue.Messages).Template);
        Assert.Equal(6, queue.Token!.Length);
        Assert.Equal(0, (await db.Users.SingleAsync(x => x.Id == fixture.Customer)).SecurityRevision);
        // Reloading/re-requesting during cooldown can use the existing code without sending another mail.
        var grant = await security.VerifyPasswordResetCodeAsync(new() { ChallengeId = repeat.ChallengeId, Code = queue.Token! }, default);
        Assert.Equal(64, grant.Token.Length);
    }

    [SqlServerFact]
    public async Task Concurrent_valid_code_requests_issue_only_one_reset_grant()
    {
        await using var fixture = await Fixture.CreateAsync();
        var queue = new CapturingEmail();
        string challengeId;
        await using (var db = fixture.Context())
            challengeId = (await Security(db, fixture.Clock, queue).RequestPasswordResetCodeAsync("customer@example.test", default)).ChallengeId;
        var code = queue.Token!;
        async Task<bool> Verify()
        {
            await using var db = fixture.Context();
            try
            {
                await Security(db, fixture.Clock).VerifyPasswordResetCodeAsync(new() { ChallengeId = challengeId, Code = code }, default);
                return true;
            }
            catch (RequestValidationException) { return false; }
        }
        Assert.Single(await Task.WhenAll(Verify(), Verify()), x => x);
        await using var check = fixture.Context();
        Assert.Single(await check.AccountSecurityTokens.Where(x => x.Purpose == "reset-password").ToListAsync());
        var challenge = await check.AccountSecurityTokens.SingleAsync(x => x.Purpose == "password-reset-code");
        Assert.NotNull(challenge.ConsumedAtUtc);
        Assert.Null(challenge.ProtectedChallengeKey);
    }

    [SqlServerFact]
    public async Task Five_wrong_codes_persist_attempts_without_locking_or_changing_the_account()
    {
        await using var fixture = await Fixture.CreateAsync();
        var queue = new CapturingEmail();
        await using var db = fixture.Context();
        var response = await Security(db, fixture.Clock, queue).RequestPasswordResetCodeAsync("customer@example.test", default);
        var correct = queue.Token!;
        var wrong = (correct[0] == '0' ? "1" : "0") + correct[1..];
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await using var attemptDb = fixture.Context();
            await Assert.ThrowsAsync<RequestValidationException>(() => Security(attemptDb, fixture.Clock)
                .VerifyPasswordResetCodeAsync(new() { ChallengeId = response.ChallengeId, Code = wrong }, default));
        }
        await using var check = fixture.Context();
        var record = await check.AccountSecurityTokens.SingleAsync(x => x.Purpose == "password-reset-code");
        Assert.Equal(5, record.FailedAttemptCount);
        Assert.NotNull(record.ConsumedAtUtc);
        Assert.Null(record.ProtectedChallengeKey);
        await Assert.ThrowsAsync<RequestValidationException>(() => Security(check, fixture.Clock)
            .VerifyPasswordResetCodeAsync(new() { ChallengeId = response.ChallengeId, Code = correct }, default));
        var user = await check.Users.SingleAsync(x => x.Id == fixture.Customer);
        Assert.Equal(0, user.SecurityRevision);
        Assert.Null(user.LockedUntilUtc);
        Assert.True(BCrypt.Net.BCrypt.Verify(Password, user.PasswordHash));
    }

    [SqlServerFact]
    public async Task Code_exchanges_once_for_a_reset_only_grant_and_reset_preserves_mfa()
    {
        await using var fixture = await Fixture.CreateAsync();
        var queue = new CapturingEmail();
        await using var db = fixture.Context();
        var security = Security(db, fixture.Clock, queue);
        var owner = await db.Users.SingleAsync(x => x.Id == fixture.Owner);
        var mfa = owner.ProtectedMfaSecret;
        var session = await Auth(db, fixture.Clock).CreateSessionAsync(owner.Id, fixture.Tenant);
        var request = await security.RequestPasswordResetCodeAsync(owner.Email, default);
        var grant = await security.VerifyPasswordResetCodeAsync(new() { ChallengeId = request.ChallengeId, Code = queue.Token! }, default);
        Assert.Equal(64, grant.Token.Length);
        Assert.Equal(600, grant.ExpiresInSeconds);
        Assert.Equal(0, owner.SecurityRevision); // Code verification is not a password/account mutation.
        await using var replayDb = fixture.Context();
        await Assert.ThrowsAsync<RequestValidationException>(() => Security(replayDb, fixture.Clock)
            .VerifyPasswordResetCodeAsync(new() { ChallengeId = request.ChallengeId, Code = queue.Token! }, default));
        await Assert.ThrowsAsync<RequestValidationException>(() => security.ConsumeTokenAsync(grant.Token, "verify-email", null, default));
        await security.ConsumeTokenAsync(grant.Token, "reset-password", "NewEmailPassword123!", default);
        Assert.Equal(mfa, owner.ProtectedMfaSecret);
        Assert.Equal(1, owner.SecurityRevision);
        Assert.True(BCrypt.Net.BCrypt.Verify("NewEmailPassword123!", owner.PasswordHash));
        await Assert.ThrowsAsync<AuthenticationFailedException>(() => Auth(replayDb, fixture.Clock).RefreshAsync(session.RefreshToken, Guid.NewGuid()));
        await Assert.ThrowsAsync<RequestValidationException>(() => Security(replayDb, fixture.Clock)
            .ConsumeTokenAsync(grant.Token, "reset-password", "AnotherPassword123!", default));
        Assert.Contains(queue.Messages, x => x.Template == "password-changed");
    }

    [SqlServerFact]
    public async Task Resend_invalidates_old_codes_and_reset_grants_then_expired_codes_fail()
    {
        await using var fixture = await Fixture.CreateAsync();
        var queue = new CapturingEmail();
        await using var db = fixture.Context();
        var security = Security(db, fixture.Clock, queue);
        var first = await security.RequestPasswordResetCodeAsync("customer@example.test", default);
        var firstCode = queue.Token!;
        var grant = await security.VerifyPasswordResetCodeAsync(new() { ChallengeId = first.ChallengeId, Code = firstCode }, default);
        fixture.Clock.Advance(TimeSpan.FromSeconds(121));
        var second = await security.RequestPasswordResetCodeAsync("customer@example.test", default);
        await using var check = fixture.Context();
        await Assert.ThrowsAsync<RequestValidationException>(() => Security(check, fixture.Clock)
            .ConsumeTokenAsync(grant.Token, "reset-password", "AnotherPassword123!", default));
        await Assert.ThrowsAsync<RequestValidationException>(() => Security(check, fixture.Clock)
            .VerifyPasswordResetCodeAsync(new() { ChallengeId = first.ChallengeId, Code = firstCode }, default));
        fixture.Clock.Advance(TimeSpan.FromMinutes(11));
        await Assert.ThrowsAsync<RequestValidationException>(() => Security(check, fixture.Clock)
            .VerifyPasswordResetCodeAsync(new() { ChallengeId = second.ChallengeId, Code = queue.Token! }, default));
    }

    [SqlServerFact]
    public async Task Verification_link_can_be_consumed_only_once_under_concurrent_requests()
    {
        await using var fixture = await Fixture.CreateAsync();
        var queue = new CapturingEmail();
        await using (var db = fixture.Context())
        {
            var user = await db.Users.SingleAsync(x => x.Id == fixture.Customer);
            user.EmailVerifiedAtUtc = null; await db.SaveChangesAsync();
            await Security(db, fixture.Clock, queue).RequestTokenAsync(user.Email, "verify-email", default);
        }
        var token = queue.Token!;
        async Task<bool> Consume()
        {
            await using var db = fixture.Context();
            try { await Security(db, fixture.Clock).ConsumeTokenAsync(token, "verify-email", null, default); return true; }
            catch (RequestValidationException) { return false; }
        }
        var results = await Task.WhenAll(Consume(), Consume());
        Assert.Single(results, x => x);
        await using var check = fixture.Context();
        Assert.NotNull((await check.Users.SingleAsync(x => x.Id == fixture.Customer)).EmailVerifiedAtUtc);
        Assert.Single(await check.AccountSecurityTokens.Where(x => x.UserId == fixture.Customer && x.ConsumedAtUtc != null).ToListAsync());
    }

    [SqlServerFact]
    public async Task Reset_racing_refresh_never_leaves_a_valid_old_revision_session()
    {
        // Repeat with fresh databases: the previous lock-order inversion was timing-dependent.
        for (var iteration = 0; iteration < 4; iteration++)
            await ResetRacingRefreshOnceAsync();
    }

    private static async Task ResetRacingRefreshOnceAsync()
    {
        await using var fixture = await Fixture.CreateAsync();
        string refreshToken;
        var queue = new CapturingEmail();
        await using (var db = fixture.Context())
        {
            refreshToken = (await Auth(db, fixture.Clock).CreateSessionAsync(fixture.Customer, null)).RefreshToken;
            var user = await db.Users.SingleAsync(x => x.Id == fixture.Customer);
            await Security(db, fixture.Clock, queue).RequestTokenAsync(user.Email, "reset-password", default);
        }
        async Task Reset()
        {
            await using var db = fixture.Context();
            await Security(db, fixture.Clock).ConsumeTokenAsync(queue.Token!, "reset-password", "NewPassword123!", default);
        }
        async Task Refresh()
        {
            await using var db = fixture.Context();
            try { await Auth(db, fixture.Clock).RefreshAsync(refreshToken, Guid.NewGuid()); }
            catch (AuthenticationFailedException) { }
            catch (DbUpdateConcurrencyException) { }
        }
        await Task.WhenAll(Reset(), Refresh());
        await using var check = fixture.Context();
        var userAfter = await check.Users.SingleAsync(x => x.Id == fixture.Customer);
        Assert.True(BCrypt.Net.BCrypt.Verify("NewPassword123!", userAfter.PasswordHash));
        Assert.Equal(1, userAfter.SecurityRevision);
        foreach (var session in await check.AuthSessions.Where(x => x.UserId == fixture.Customer).ToListAsync())
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => Security(check, fixture.Clock).EnsureSessionAsync(session, userAfter, default));
    }

    [SqlServerFact]
    public async Task Security_locked_refresh_replays_the_same_attempt_and_commits_reuse_revocation()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Context();
        var auth = Auth(db, fixture.Clock);
        var original = await auth.CreateSessionAsync(fixture.Customer, null);
        var attempt = Guid.NewGuid();
        var rotated = await auth.RefreshAsync(original.RefreshToken, attempt);
        var replayed = await auth.RefreshAsync(original.RefreshToken, attempt);
        Assert.True(rotated.RefreshToken == replayed.RefreshToken);
        await Assert.ThrowsAsync<AuthenticationFailedException>(() => auth.RefreshAsync(original.RefreshToken, Guid.NewGuid()));
        await using var check = fixture.Context();
        var sessions = await check.AuthSessions.Where(x => x.UserId == fixture.Customer).ToListAsync();
        Assert.Equal(2, sessions.Count);
        Assert.All(sessions, session => Assert.NotNull(session.RevokedAtUtc));
    }

    [SqlServerFact]
    public async Task Concurrent_same_attempt_refresh_under_security_lock_is_idempotent()
    {
        await using var fixture = await Fixture.CreateAsync();
        string original;
        await using (var db = fixture.Context())
            original = (await Auth(db, fixture.Clock).CreateSessionAsync(fixture.Customer, null)).RefreshToken;
        var attempt = Guid.NewGuid();
        async Task<AuthResponseDto> Refresh()
        {
            await using var db = fixture.Context();
            return await Auth(db, fixture.Clock).RefreshAsync(original, attempt);
        }
        var responses = await Task.WhenAll(Refresh(), Refresh());
        Assert.True(responses[0].RefreshToken == responses[1].RefreshToken);
        await using var check = fixture.Context();
        Assert.Equal(2, await check.AuthSessions.CountAsync(x => x.UserId == fixture.Customer));
        Assert.Equal(1, await check.AuthSessions.CountAsync(x => x.UserId == fixture.Customer && x.RevokedAtUtc == null));
    }

    [SqlServerFact]
    public async Task Pretracked_session_and_user_are_reloaded_before_a_security_locked_refresh()
    {
        await using var fixture = await Fixture.CreateAsync();
        string original;
        Guid family;
        await using (var db = fixture.Context())
        {
            var session = await Auth(db, fixture.Clock).CreateSessionAsync(fixture.Customer, null);
            original = session.RefreshToken;
            family = (await db.AuthSessions.SingleAsync(x => x.UserId == fixture.Customer)).FamilyId;
        }
        await using var stale = fixture.Context();
        await stale.Users.SingleAsync(x => x.Id == fixture.Customer);
        await stale.AuthSessions.SingleAsync(x => x.UserId == fixture.Customer);
        await using (var other = fixture.Context()) await Security(other, fixture.Clock).RevokeFamilyAsync(fixture.Customer, family, default);
        await Assert.ThrowsAsync<AuthenticationFailedException>(() => Auth(stale, fixture.Clock).RefreshAsync(original, Guid.NewGuid()));
        await using var check = fixture.Context();
        var stored = Assert.Single(await check.AuthSessions.Where(x => x.UserId == fixture.Customer).ToListAsync());
        Assert.NotNull(stored.RevokedAtUtc);
    }

    [SqlServerFact]
    public async Task Family_revocation_racing_refresh_cannot_resurrect_access()
    {
        await using var fixture = await Fixture.CreateAsync();
        string refresh;
        Guid family;
        await using (var db = fixture.Context())
        {
            refresh = (await Auth(db, fixture.Clock).CreateSessionAsync(fixture.Customer, null)).RefreshToken;
            family = await db.AuthSessions.Select(x => x.FamilyId).SingleAsync();
        }
        async Task Revoke()
        {
            await using var db = fixture.Context(); await Security(db, fixture.Clock).RevokeFamilyAsync(fixture.Customer, family, default);
        }
        async Task Refresh()
        {
            await using var db = fixture.Context();
            try { await Auth(db, fixture.Clock).RefreshAsync(refresh, Guid.NewGuid()); }
            catch (AuthenticationFailedException) { }
            catch (DbUpdateConcurrencyException) { }
        }
        await Task.WhenAll(Revoke(), Refresh());
        await using var check = fixture.Context();
        Assert.True(await check.RevokedSessionFamilies.AnyAsync(x => x.FamilyId == family));
        var user = await check.Users.SingleAsync(x => x.Id == fixture.Customer);
        foreach (var session in await check.AuthSessions.Where(x => x.FamilyId == family).ToListAsync())
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => Security(check, fixture.Clock).EnsureSessionAsync(session, user, default));
    }

    [SqlServerFact]
    public async Task Lockout_and_MFA_setup_replay_and_recovery_are_persisted()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Context();
        var service = Security(db, fixture.Clock);
        var user = await db.Users.SingleAsync(x => x.Id == fixture.Customer);
        for (var attempt = 0; attempt < 5; attempt++)
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => service.VerifyLoginAsync(user, "wrong", null, default));
        await Assert.ThrowsAsync<AuthenticationFailedException>(() => service.VerifyLoginAsync(user, Password, null, default));
        fixture.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.False(await service.VerifyLoginAsync(user, Password, null, default));
        var setup = await service.BeginMfaAsync(user.Id, new MfaProofDto { Password = Password }, default);
        var totp = new Totp(Base32Encoding.ToBytes(setup.Secret));
        var recovery = await service.ConfirmMfaAsync(user.Id, totp.ComputeTotp(fixture.Clock.GetUtcNow().UtcDateTime), default);
        Assert.Equal(10, recovery.Count);
        await Assert.ThrowsAsync<AuthenticationFailedException>(() => service.VerifyLoginAsync(user, Password,
            totp.ComputeTotp(fixture.Clock.GetUtcNow().UtcDateTime), default));
        fixture.Clock.Advance(TimeSpan.FromSeconds(31));
        Assert.True(await service.VerifyLoginAsync(user, Password, totp.ComputeTotp(fixture.Clock.GetUtcNow().UtcDateTime), default));
        Assert.True(await service.VerifyLoginAsync(user, Password, recovery[0], default));
        await Assert.ThrowsAsync<AuthenticationFailedException>(() => service.VerifyLoginAsync(user, Password, recovery[0], default));
    }

    [SqlServerFact]
    public async Task Invitation_acceptance_is_recipient_bound_single_use_and_atomic_with_membership()
    {
        await using var fixture = await Fixture.CreateAsync();
        Guid id;
        await using (var db = fixture.Context(fixture.Tenant))
        {
            var recipient = await db.Users.SingleAsync(x => x.Id == fixture.Customer);
            id = await new EmployeeInvitationService(db, fixture.Clock, new CapturingEmail()).CreateAsync(fixture.Owner,
                new CreateEmployeeDto { Email = recipient.Email, Title = "Specialist" });
            Assert.False(await db.Employees.IgnoreQueryFilters().AnyAsync(x => x.UserId == fixture.Customer));
            Assert.False(await db.UserRoleAssignments.AnyAsync(x => x.UserId == fixture.Customer && x.Role == UserRole.Employee));
        }
        await using (var db = fixture.Context())
            await Assert.ThrowsAsync<ResourceNotFoundException>(() => new EmployeeInvitationService(db, fixture.Clock, new CapturingEmail())
                .DecideAsync(fixture.Admin, id, new InvitationDecisionDto { Accept = true }));
        async Task<bool> Accept()
        {
            await using var db = fixture.Context();
            try { await new EmployeeInvitationService(db, fixture.Clock, new CapturingEmail()).DecideAsync(fixture.Customer, id, new InvitationDecisionDto { Accept = true }); return true; }
            catch (ConflictException) { return false; }
        }
        Assert.Single(await Task.WhenAll(Accept(), Accept()), x => x);
        await using var check = fixture.Context();
        Assert.Equal(1, await check.Employees.IgnoreQueryFilters().CountAsync(x => x.UserId == fixture.Customer));
        Assert.Equal(1, await check.UserRoleAssignments.CountAsync(x => x.UserId == fixture.Customer && x.Role == UserRole.Employee));
        Assert.Equal("Accepted", (await check.EmployeeInvitations.SingleAsync(x => x.Id == id)).Status);
    }

    [SqlServerFact]
    public async Task Invitations_can_be_rejected_cancelled_and_renewed_without_silent_membership()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var ownerDb = fixture.Context(fixture.Tenant);
        var queue = new CapturingEmail();
        var service = new EmployeeInvitationService(ownerDb, fixture.Clock, queue);
        var recipient = await ownerDb.Users.SingleAsync(x => x.Id == fixture.Customer);
        var id = await service.CreateAsync(fixture.Owner, new CreateEmployeeDto { Email = recipient.Email, Title = "Specialist" });
        var oldToken = queue.Token!;
        fixture.Clock.Advance(TimeSpan.FromMinutes(3));
        await service.ManageAsync(fixture.Owner, id, "Renew requested by owner.", true);
        await using var recipientDb = fixture.Context();
        var recipientService = new EmployeeInvitationService(recipientDb, fixture.Clock, new CapturingEmail());
        await Assert.ThrowsAsync<RequestValidationException>(() => recipientService.DecideAsync(fixture.Customer, id,
            new InvitationDecisionDto { Accept = true, Token = oldToken }));
        await recipientService.DecideAsync(fixture.Customer, id, new InvitationDecisionDto { Accept = false, Token = queue.Token });
        Assert.False(await recipientDb.Employees.IgnoreQueryFilters().AnyAsync());
        ownerDb.ChangeTracker.Clear();
        var second = await service.CreateAsync(fixture.Owner, new CreateEmployeeDto { Email = recipient.Email, Title = "Specialist" });
        await service.ManageAsync(fixture.Owner, second, "Owner cancelled the invitation.", false);
        recipientDb.ChangeTracker.Clear();
        await Assert.ThrowsAsync<ConflictException>(() => recipientService.DecideAsync(fixture.Customer, second, new InvitationDecisionDto { Accept = true }));
    }

    [SqlServerFact]
    public async Task Business_proof_is_consumed_once_and_pending_businesses_are_not_discoverable()
    {
        await using var fixture = await Fixture.CreateAsync();
        var appId = Guid.NewGuid();
        var nonce = Guid.NewGuid();
        await using var db = fixture.Context();
        var identity = new IdentityRepository(db);
        var security = Security(db, fixture.Clock);
        var request = new RegisterBusinessDto { ApplicationId = appId, OwnerFirstName = "New", OwnerLastName = "Owner",
            OwnerEmail = "new-owner@example.test", OwnerPassword = Password, BusinessName = "New Salon", Category = "Salon",
            ProvinceId = 34, DistrictId = 1, NeighborhoodId = 2, Street = "Test Street", AddressDetail = "Test building", LocationVerificationToken = "proof" };
        var businessService = new BusinessService(identity, new GenericRepository<Ayarla.Domain.Entities.Shared.Tenant>(db), new GenericRepository<Business>(db),
            new UnitOfWork(db), Auth(db, fixture.Clock), new BoundLocation(nonce), db, security);
        var response = await businessService.RegisterBusinessAsync(request);
        Assert.Equal(1, await db.ConsumedLocationProofs.CountAsync(x => x.ApplicationId == appId));
        var pending = await db.Businesses.SingleAsync(x => x.Name == "New Salon");
        Assert.Equal(pending.TenantId, response.TenantId);
        Assert.True(await db.AuthSessions.AnyAsync(x => x.UserId == pending.OwnerId && x.TenantId == pending.TenantId));
        Assert.Equal(BusinessVerificationStatus.PendingVerification, pending.VerificationStatus);
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => new DiscoveryManager(db, fixture.Clock).GetBusinessDetailAsync(pending.Id));
        // Changing the applicant cannot replay the same protected nonce/application.
        request.OwnerEmail = "other-owner@example.test";
        await Assert.ThrowsAsync<ConflictException>(() => businessService.RegisterBusinessAsync(request));
    }

    [SqlServerFact]
    public async Task Blocks_are_enforced_and_suspension_appeal_restores_only_its_own_sanction()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Context();
        var moderation = new ModerationService(db, fixture.Clock);
        await moderation.BlockAsync(fixture.Customer, fixture.Owner, "Do not contact me again.", true);
        await Assert.ThrowsAsync<ForbiddenException>(() => new ChatManager(db, fixture.Clock).StartConversationAsync(fixture.Customer, fixture.Business));
        await moderation.BlockAsync(fixture.Customer, fixture.Owner, "Communication can resume.", false);
        var report = await moderation.ReportAsync(fixture.Customer, new CreateReportDto { TargetKind = "User", TargetId = fixture.Owner, Reason = "Abusive communication reported." });
        await moderation.DecideAsync(fixture.Admin, report, new ModerationDecisionDto { Action = "Suspend", Reason = "Policy violation confirmed." }, false);
        Assert.True((await db.Users.SingleAsync(x => x.Id == fixture.Owner)).IsTrustSuspended);
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => new DiscoveryManager(db, fixture.Clock).GetBusinessDetailAsync(fixture.Business));
        Assert.Contains(await moderation.ListAsync(fixture.Owner, false), x => x.Id == report && x.CanAppeal);
        await moderation.AppealAsync(fixture.Owner, report, "Please reconsider this decision.");
        await moderation.DecideAsync(fixture.Admin, report, new ModerationDecisionDto { Action = "Restore", Reason = "Appeal evidence accepted." }, true);
        Assert.False((await db.Users.SingleAsync(x => x.Id == fixture.Owner)).IsTrustSuspended);
        Assert.False((await db.ModerationReports.SingleAsync(x => x.Id == report)).EnforcementActive);
        Assert.True(await db.TrustAuditEvents.AnyAsync(x => x.TargetId == report && x.ActorUserId == fixture.Admin));
    }

    [SqlServerFact]
    public async Task Business_decisions_reload_pretracked_rows_and_require_evidence_with_audited_appeal()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Context(fixture.Tenant);
        var business = await db.Businesses.SingleAsync(x => x.Id == fixture.Business);
        business.VerificationStatus = BusinessVerificationStatus.PendingVerification;
        await db.SaveChangesAsync();
        var trust = new BusinessTrustService(db, fixture.Clock);
        await Assert.ThrowsAsync<RequestValidationException>(() => trust.DecideAsync(fixture.Admin, business.Id,
            new BusinessDecisionDto { Status = "Verified", Reason = "GPS signal is not sufficient." }));
        var owner = await db.Users.SingleAsync(x => x.Id == fixture.Owner);
        owner.EmailVerifiedAtUtc = null; await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ConflictException>(() => trust.DecideAsync(fixture.Admin, business.Id,
            new BusinessDecisionDto { Status = "Verified", Reason = "Independent evidence reviewed.", Evidence = "Business document reviewed manually." }));
        owner.EmailVerifiedAtUtc = Start.UtcDateTime; await db.SaveChangesAsync();
        await trust.DecideAsync(fixture.Admin, business.Id, new BusinessDecisionDto { Status = "Rejected", Reason = "Independent evidence not sufficient." });
        await trust.SubmitAppealAsync(fixture.Owner, "Additional evidence is now available.");
        await trust.DecideAsync(fixture.Admin, business.Id, new BusinessDecisionDto { Status = "Verified",
            Reason = "Appeal evidence reviewed independently.", Evidence = "Business document and contact reviewed manually." });
        Assert.Null(business.VerificationAppeal);
        Assert.Equal(BusinessVerificationStatus.Verified, business.VerificationStatus);
        Assert.Equal(fixture.Admin, business.VerifiedBy);
        Assert.Equal(fixture.Business, (await new DiscoveryManager(db, fixture.Clock).GetBusinessDetailAsync(business.Id)).BusinessId);
        Assert.Equal(3, await db.TrustAuditEvents.CountAsync(x => x.TargetId == business.Id));
        await trust.DecideAsync(fixture.Admin, business.Id, new BusinessDecisionDto { Status = "Suspended", Reason = "New policy concern needs review." });
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => new DiscoveryManager(db, fixture.Clock).GetBusinessDetailAsync(business.Id));
    }

    [SqlServerFact]
    public async Task Hidden_messages_keep_evidence_and_can_be_appealed_even_after_archiving()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Context();
        var chat = new ChatManager(db, fixture.Clock);
        var actor = new ChatActor(fixture.Customer, null, [UserRole.Customer]);
        var conversation = await chat.StartConversationAsync(fixture.Customer, fixture.Business);
        var message = await chat.SendMessageAsync(actor, conversation.ConversationId, Guid.NewGuid(), "Message reported for review.");
        var moderation = new ModerationService(db, fixture.Clock);
        var report = await moderation.ReportAsync(fixture.Customer, new CreateReportDto { TargetKind = "ChatMessage", TargetId = message.MessageId, Reason = "This message needs moderation." });
        await moderation.DecideAsync(fixture.Admin, report, new ModerationDecisionDto { Action = "Hide", Reason = "Content policy concern confirmed." }, false);
        Assert.Empty(await chat.GetMessagesAsync(actor, conversation.ConversationId, null, 20));
        var stored = await db.ChatMessages.IgnoreQueryFilters().SingleAsync(x => x.Id == message.MessageId);
        Assert.Equal("Message reported for review.", stored.Body);
        stored.IsActive = false; await db.SaveChangesAsync();
        Assert.Contains(await moderation.ListAsync(fixture.Customer, false), x => x.Id == report && x.CanAppeal);
        await moderation.AppealAsync(fixture.Customer, report, "Please review the original context.");
        await moderation.DecideAsync(fixture.Admin, report, new ModerationDecisionDto { Action = "Restore", Reason = "Context establishes no policy violation." }, true);
        Assert.False(stored.IsModerationHidden);
        Assert.False(stored.IsActive); // An appeal never silently reactivates archived content.
    }

    private static AccountSecurityService Security(AppDbContext db, TimeProvider clock, CapturingEmail? queue = null) => new(db, clock, new TestProtector(), queue ?? new CapturingEmail());
    private static AuthService Auth(AppDbContext db, TimeProvider clock) => new(new IdentityRepository(db), new TestJwt(clock), new RefreshTokenProvider(),
        new JwtOptions { AccessTokenExpiryMinutes = 15, RefreshTokenExpiryDays = 30 }, clock, new NoPush(), Security(db, clock));
    private sealed class TestJwt(TimeProvider clock) : IJwtProvider
    {
        public AccessTokenResult GenerateAccessToken(Guid userId, string email, IReadOnlyCollection<UserRole> roles, Guid? tenantId) =>
            new("test-access-token", clock.GetUtcNow().UtcDateTime.AddMinutes(15));
    }
    private sealed class NoPush : IPushDeviceService
    {
        public Task RegisterAsync(Guid userId, Ayarla.Application.DTOs.Notifications.RegisterPushDeviceDto request, CancellationToken ct = default) => Task.CompletedTask;
        public Task UnregisterAsync(Guid userId, string deviceInstallationId, CancellationToken ct = default) => Task.CompletedTask;
    }
    private sealed class CapturingEmail : IAccountEmailQueue
    {
        public string? Token { get; private set; }
        public List<(string Recipient, string Template, string? Token)> Messages { get; } = [];
        public void Enqueue(string email, string template, string? token = null)
        {
            Messages.Add((email, template, token));
            if (token is not null) Token = token;
        }
    }
    private sealed class TestProtector : ISecuritySecretProtector
    {
        public string Protect(string purpose, string value) => purpose + ":" +
            (purpose == "password-reset-challenge" ? Guid.NewGuid().ToString("N") + ":" : string.Empty) + value;
        public string Unprotect(string purpose, string value) => value[(purpose.Length + 1 +
            (purpose == "password-reset-challenge" ? 33 : 0))..];
    }
    private sealed class BoundLocation(Guid nonce) : IBusinessLocationVerificationService
    {
        public Task<Ayarla.Application.DTOs.BusinessLocation.BusinessLocationVerificationDto> VerifyAsync(Ayarla.Application.DTOs.BusinessLocation.VerifyBusinessLocationDto request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public VerifiedBusinessLocation ReadVerifiedLocation(string token, int provinceId, int districtId, int neighborhoodId, string street, string addressDetail) => throw new NotSupportedException();
        public VerifiedBusinessLocation ReadApplicationBoundLocation(string token, Guid applicationId, string email, int provinceId, int districtId, int neighborhoodId, string street, string addressDetail) =>
            new("Istanbul", "Test District", "Test Neighborhood", 41, 29, "Europe/Istanbul", applicationId, nonce);
    }
    private sealed class MutableClock : TimeProvider
    {
        private DateTimeOffset _now = Start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan span) => _now += span;
    }
    private sealed class TenantScope(Guid? id) : ITenantService { public Guid? GetTenantId() => id; }
    private sealed class Fixture : IAsyncDisposable
    {
        private const string Prefix = "Ayarla_Trust_";
        private readonly string _connection;
        public Guid Owner { get; private set; }
        public Guid Customer { get; private set; }
        public Guid Admin { get; private set; }
        public Guid Tenant { get; private set; }
        public Guid Business { get; private set; }
        public MutableClock Clock { get; } = new();
        private Fixture(string connection) => _connection = connection;
        public AppDbContext Context(Guid? tenant = null) => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_connection, sql => sql.UseNetTopologySuite()).Options, new TenantScope(tenant));
        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER")
                ?? throw new InvalidOperationException("AYARLA_TEST_SQLSERVER required.")) { InitialCatalog = Prefix + Guid.NewGuid().ToString("N") }.ConnectionString;
            var fixture = new Fixture(connection);
            try
            {
                await using var db = fixture.Context(); await db.Database.MigrateAsync();
                AppUser User(string label) => new() { FirstName = label, LastName = "Test", Email = label + "@example.test", NormalizedEmail = (label + "@example.test").ToUpperInvariant(),
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password), EmailVerifiedAtUtc = Start.UtcDateTime };
                var owner = User("owner"); var customer = User("customer"); var admin = User("admin");
                owner.ProtectedMfaSecret = new TestProtector().Protect("mfa", Base32Encoding.ToString(new byte[20]));
                var tenant = Ayarla.Domain.Entities.Shared.Tenant.Create("Trust Salon", "trust-" + Guid.NewGuid().ToString("N"));
                var business = new Business { TenantId = tenant.Id, OwnerId = owner.Id, Name = "Trust Salon", Category = "Salon",
                    City = "Istanbul", District = "Test District", Neighborhood = "Test Neighborhood", Street = "Test Street", AddressDetail = "Test building",
                    Location = new Point(29, 41) { SRID = 4326 }, VerificationStatus = BusinessVerificationStatus.Verified };
                db.AddRange(owner, customer, admin, tenant, business, UserRoleAssignment.Create(owner.Id, UserRole.BusinessOwner, tenant.Id),
                    UserRoleAssignment.Create(customer.Id, UserRole.Customer), UserRoleAssignment.Create(admin.Id, UserRole.SuperAdmin));
                await db.SaveChangesAsync();
                fixture.Owner = owner.Id; fixture.Customer = customer.Id; fixture.Admin = admin.Id; fixture.Tenant = tenant.Id; fixture.Business = business.Id;
                return fixture;
            }
            catch { await fixture.DisposeAsync(); throw; }
        }
        public async ValueTask DisposeAsync()
        {
            var database = new SqlConnectionStringBuilder(_connection).InitialCatalog;
            if (!database.StartsWith(Prefix, StringComparison.Ordinal) || !Guid.TryParseExact(database[Prefix.Length..], "N", out _))
                throw new InvalidOperationException("Refusing to delete a non-test database.");
            await using var db = Context(); await db.Database.EnsureDeletedAsync();
        }
    }
}
