using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Authentication;

namespace Ayarla.Infrastructure.Services;

public class AuthService : IAuthService
{
    private readonly IIdentityRepository _identityRepository;
    private readonly IJwtProvider _jwtProvider;
    private readonly IRefreshTokenProvider _refreshTokenProvider;
    private readonly JwtOptions _jwtOptions;
    private readonly TimeProvider _timeProvider;
    private readonly IPushDeviceService _pushDeviceService;
    private readonly IAccountSecurityService? _accountSecurity;
    private readonly BusinessOwnerAccessOptions _businessOwnerAccessOptions = new();
    private static readonly string DummyPasswordHash = BCrypt.Net.BCrypt.HashPassword("not-an-account-password");

    public AuthService(IIdentityRepository identityRepository, IJwtProvider jwtProvider,
        IRefreshTokenProvider refreshTokenProvider, JwtOptions jwtOptions, TimeProvider timeProvider,
        IPushDeviceService pushDeviceService, IAccountSecurityService accountSecurity,
        BusinessOwnerAccessOptions? businessOwnerAccessOptions = null)
        : this(identityRepository, jwtProvider, refreshTokenProvider, jwtOptions, timeProvider, pushDeviceService)
    {
        _accountSecurity = accountSecurity;
        _businessOwnerAccessOptions = businessOwnerAccessOptions ?? new BusinessOwnerAccessOptions();
    }

    public AuthService(
        IIdentityRepository identityRepository,
        IJwtProvider jwtProvider,
        IRefreshTokenProvider refreshTokenProvider,
        JwtOptions jwtOptions,
        TimeProvider timeProvider)
        : this(
            identityRepository,
            jwtProvider,
            refreshTokenProvider,
            jwtOptions,
            timeProvider,
            NoOpPushDeviceService.Instance)
    {
    }

    public AuthService(
        IIdentityRepository identityRepository,
        IJwtProvider jwtProvider,
        IRefreshTokenProvider refreshTokenProvider,
        JwtOptions jwtOptions,
        TimeProvider timeProvider,
        IPushDeviceService pushDeviceService)
    {
        _identityRepository = identityRepository;
        _jwtProvider = jwtProvider;
        _refreshTokenProvider = refreshTokenProvider;
        _jwtOptions = jwtOptions;
        _timeProvider = timeProvider;
        _pushDeviceService = pushDeviceService;
    }

    public async Task<AuthResponseDto> RegisterAsync(
        RegisterDto request,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(request.Email);
        var existingUser = await _identityRepository.FindUserByNormalizedEmailAsync(
            normalizedEmail,
            cancellationToken);

        if (existingUser is not null)
        {
            throw new ConflictException("This email address is already in use.");
        }

        var user = new AppUser
        {
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Email = request.Email.Trim(),
            NormalizedEmail = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password)
        };
        var customerRole = UserRoleAssignment.Create(user.Id, UserRole.Customer);

        await _identityRepository.AddUserAsync(user, cancellationToken);
        await _identityRepository.AddRoleAssignmentAsync(customerRole, cancellationToken);

        // The account, first session, verification token and outbox use the same SaveChanges.
        _accountSecurity?.QueueInitialEmailVerification(user);

        return await CreateSessionInternalAsync(
            user,
            [customerRole],
            tenantId: null,
            familyId: null,
            cancellationToken);
    }

    public async Task<AuthResponseDto> LoginAsync(
        LoginDto request,
        CancellationToken cancellationToken = default)
    {
        var user = await _identityRepository.FindUserByNormalizedEmailAsync(
            NormalizeEmail(request.Email),
            cancellationToken);

        if (user is null)
        {
            BCrypt.Net.BCrypt.Verify(request.Password, DummyPasswordHash);
            throw new AuthenticationFailedException("E-posta, parola veya güvenlik kodu geçersiz. Daha sonra tekrar dene.");
        }
        var mfaVerified = _accountSecurity is not null
            ? await _accountSecurity.VerifyLoginAsync(user, request.Password, request.MfaCode, cancellationToken)
            : false;
        if (_accountSecurity is null && !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            throw new AuthenticationFailedException("Email or password is incorrect.");
        }

        var assignments = await _identityRepository.GetRoleAssignmentsAsync(user.Id, cancellationToken);
        var selectedTenantId = ResolveTenantSelection(request.TenantId, assignments);

        return await CreateSessionInternalAsync(
            user,
            assignments,
            selectedTenantId,
            familyId: null,
            cancellationToken,
            mfaVerified);
    }

    public async Task<AuthResponseDto> RefreshAsync(
        string refreshToken,
        Guid refreshAttemptId,
        CancellationToken cancellationToken = default)
    {
        if (refreshAttemptId == Guid.Empty)
        {
            throw new RequestValidationException(
                "Refresh attempt ID is required.",
                new Dictionary<string, string[]>
                {
                    ["RefreshAttemptId"] = ["Refresh attempt ID is required."]
                });
        }

        var tokenHash = _refreshTokenProvider.HashToken(refreshToken);
        var session = await _identityRepository.FindSessionByTokenHashAsync(tokenHash, cancellationToken)
            ?? throw new AuthenticationFailedException("Refresh token is invalid.");
        return _accountSecurity is null
            ? await RefreshSessionCoreAsync(session, refreshToken, refreshAttemptId, cancellationToken)
            : await _accountSecurity.ExecuteSessionRefreshAsync(session,
                ct => RefreshSessionCoreAsync(session, refreshToken, refreshAttemptId, ct), cancellationToken);
    }

    private async Task<AuthResponseDto> RefreshSessionCoreAsync(AuthSession session, string refreshToken,
        Guid refreshAttemptId, CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        if (session.RevokedAtUtc is not null)
        {
            if (session.RefreshAttemptId == refreshAttemptId &&
                string.Equals(session.RevocationReason, "Rotated", StringComparison.Ordinal))
            {
                return await ReplayRotationAsync(
                    session,
                    refreshToken,
                    refreshAttemptId,
                    nowUtc,
                    cancellationToken);
            }

            await _identityRepository.RevokeSessionFamilyAsync(
                session.FamilyId,
                nowUtc,
                "Refresh token reuse detected",
                cancellationToken);
            await _identityRepository.SaveChangesAsync(cancellationToken);
            throw new AuthenticationFailedException("Refresh token reuse detected.");
        }

        if (!session.IsUsable(nowUtc))
        {
            session.Revoke(nowUtc, "Expired");
            await _identityRepository.SaveChangesAsync(cancellationToken);
            throw new AuthenticationFailedException("Refresh token has expired.");
        }

        var user = await _identityRepository.GetUserByIdAsync(session.UserId, cancellationToken)
            ?? throw new AuthenticationFailedException("The user for this session no longer exists.");
        var assignments = await _identityRepository.GetRoleAssignmentsAsync(user.Id, cancellationToken);
        if (_accountSecurity is not null)
            await _accountSecurity.EnsureSessionAsync(session, user, cancellationToken);
        ValidateTenantAccess(session.TenantId, assignments, authenticationFailure: true);

        var replacementToken = _refreshTokenProvider.GenerateReplacementToken(
            refreshToken,
            refreshAttemptId);
        session.Rotate(nowUtc, replacementToken.Hash, refreshAttemptId);

        var replacementSession = AuthSession.Create(
            user.Id,
            session.TenantId,
            replacementToken.Hash,
            nowUtc.AddDays(_jwtOptions.RefreshTokenExpiryDays),
            session.FamilyId,
            session.SecurityRevision,
            session.MfaVerified);
        await _identityRepository.AddSessionAsync(replacementSession, cancellationToken);

        var accessToken = GenerateAccessToken(user, assignments, session.TenantId, replacementSession);
        await _identityRepository.SaveChangesAsync(cancellationToken);

        return BuildResponse(
            user,
            assignments,
            session.TenantId,
            accessToken,
            replacementToken.Token,
            replacementSession.ExpiresAtUtc,
            replacementSession.MfaVerified);
    }

    private async Task<AuthResponseDto> ReplayRotationAsync(
        AuthSession rotatedSession,
        string currentRefreshToken,
        Guid refreshAttemptId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var replacementToken = _refreshTokenProvider.GenerateReplacementToken(
            currentRefreshToken,
            refreshAttemptId);
        if (!string.Equals(
                rotatedSession.ReplacedByTokenHash,
                replacementToken.Hash,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The recorded refresh rotation does not match its deterministic replacement.");
        }

        var replacementSession = await _identityRepository.FindSessionByTokenHashAsync(
            replacementToken.Hash,
            cancellationToken);
        if (replacementSession is null ||
            replacementSession.FamilyId != rotatedSession.FamilyId ||
            replacementSession.UserId != rotatedSession.UserId ||
            replacementSession.TenantId != rotatedSession.TenantId ||
            !string.Equals(
                replacementSession.RefreshTokenHash,
                rotatedSession.ReplacedByTokenHash,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The replacement refresh session failed its integrity checks.");
        }

        if (!replacementSession.IsUsable(nowUtc))
        {
            throw new AuthenticationFailedException(
                "The replacement refresh token is no longer usable.");
        }

        var user = await _identityRepository.GetUserByIdAsync(
            replacementSession.UserId,
            cancellationToken)
            ?? throw new AuthenticationFailedException(
                "The user for this session no longer exists.");
        var assignments = await _identityRepository.GetRoleAssignmentsAsync(
            user.Id,
            cancellationToken);
        if (_accountSecurity is not null)
            await _accountSecurity.EnsureSessionAsync(replacementSession, user, cancellationToken);
        ValidateTenantAccess(
            replacementSession.TenantId,
            assignments,
            authenticationFailure: true);

        return BuildResponse(
            user,
            assignments,
            replacementSession.TenantId,
            GenerateAccessToken(user, assignments, replacementSession.TenantId, replacementSession),
            replacementToken.Token,
            replacementSession.ExpiresAtUtc,
            replacementSession.MfaVerified);
    }

    public async Task RevokeAsync(
        string refreshToken,
        string? deviceInstallationId = null,
        CancellationToken cancellationToken = default)
    {
        var tokenHash = _refreshTokenProvider.HashToken(refreshToken);
        var session = await _identityRepository.FindSessionByTokenHashAsync(tokenHash, cancellationToken);
        if (session is null)
        {
            return;
        }

        if (_accountSecurity is not null)
            await _accountSecurity.RevokeFamilyAsync(session.UserId, session.FamilyId, cancellationToken);

        await _identityRepository.RevokeSessionFamilyAsync(
            session.FamilyId,
            _timeProvider.GetUtcNow().UtcDateTime,
            "Signed out",
            cancellationToken);
        if (!string.IsNullOrWhiteSpace(deviceInstallationId))
        {
            await _pushDeviceService.UnregisterAsync(
                session.UserId,
                deviceInstallationId,
                cancellationToken);
        }
        await _identityRepository.SaveChangesAsync(cancellationToken);
    }

    public Task<AuthResponseDto> SelectTenantAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken = default) =>
        CreateSessionAsync(userId, tenantId, cancellationToken);

    public async Task<AuthResponseDto> SelectTenantWithSessionAsync(Guid userId, Guid tenantId,
        Guid familyId, CancellationToken cancellationToken = default)
    {
        if (_accountSecurity is null) return await SelectTenantAsync(userId, tenantId, cancellationToken);
        var user = await _identityRepository.GetUserByIdAsync(userId, cancellationToken)
            ?? throw new AuthenticationFailedException("User not found.");
        var source = await _accountSecurity.GetActiveFamilyAsync(userId, familyId, cancellationToken);
        await _accountSecurity.EnsureSessionAsync(source, user, cancellationToken);
        var assignments = await _identityRepository.GetRoleAssignmentsAsync(userId, cancellationToken);
        return await CreateSessionInternalAsync(user, assignments, tenantId, familyId,
            cancellationToken, source.MfaVerified);
    }

    public async Task<AuthResponseDto> CreateSessionAsync(
        Guid userId,
        Guid? tenantId,
        CancellationToken cancellationToken = default)
    {
        var user = await _identityRepository.GetUserByIdAsync(userId, cancellationToken)
            ?? throw new AuthenticationFailedException("User not found.");
        var assignments = await _identityRepository.GetRoleAssignmentsAsync(userId, cancellationToken);
        ValidateTenantAccess(tenantId, assignments);

        return await CreateSessionInternalAsync(
            user,
            assignments,
            tenantId,
            familyId: null,
            cancellationToken);
    }

    private async Task<AuthResponseDto> CreateSessionInternalAsync(
        AppUser user,
        IReadOnlyCollection<UserRoleAssignment> assignments,
        Guid? tenantId,
        Guid? familyId,
        CancellationToken cancellationToken,
        bool mfaVerified = false)
    {
        ValidateTenantAccess(tenantId, assignments);

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var refreshToken = _refreshTokenProvider.GenerateToken();
        var session = AuthSession.Create(
            user.Id,
            tenantId,
            refreshToken.Hash,
            nowUtc.AddDays(_jwtOptions.RefreshTokenExpiryDays),
            familyId,
            user.SecurityRevision,
            mfaVerified);
        var accessToken = GenerateAccessToken(user, assignments, tenantId, session);

        await _identityRepository.AddSessionAsync(session, cancellationToken);
        await _identityRepository.SaveChangesAsync(cancellationToken);

        return BuildResponse(
            user,
            assignments,
            tenantId,
            accessToken,
            refreshToken.Token,
            session.ExpiresAtUtc,
            session.MfaVerified);
    }

    private Ayarla.Application.Models.Auth.AccessTokenResult GenerateAccessToken(
        AppUser user,
        IReadOnlyCollection<UserRoleAssignment> assignments,
        Guid? tenantId,
        AuthSession session)
    {
        var roles = assignments
            .Where(assignment => assignment.TenantId is null || assignment.TenantId == tenantId)
            .Select(assignment => assignment.Role)
            .Distinct()
            .ToArray();

        return _jwtProvider.GenerateAccessToken(user.Id, user.Email, roles, tenantId,
            session.FamilyId, session.SecurityRevision, session.MfaVerified);
    }

    private AuthResponseDto BuildResponse(
        AppUser user,
        IReadOnlyCollection<UserRoleAssignment> assignments,
        Guid? tenantId,
        Ayarla.Application.Models.Auth.AccessTokenResult accessToken,
        string refreshToken,
        DateTime refreshTokenExpiresAtUtc,
        bool mfaVerified = false)
    {
        var effectiveRoles = assignments
            .Where(assignment => assignment.TenantId is null || assignment.TenantId == tenantId)
            .Select(assignment => assignment.Role.ToString())
            .Distinct()
            .OrderBy(role => role, StringComparer.Ordinal)
            .ToArray();

        var tenants = assignments
            .Where(assignment => assignment.TenantId.HasValue)
            .GroupBy(assignment => assignment.TenantId!.Value)
            .Select(group => new TenantAccessDto
            {
                TenantId = group.Key,
                TenantName = group.Select(assignment => assignment.Tenant?.Name)
                    .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? string.Empty,
                Roles = group.Select(assignment => assignment.Role.ToString())
                    .Distinct()
                    .OrderBy(role => role, StringComparer.Ordinal)
                    .ToArray()
            })
            .OrderBy(tenant => tenant.TenantName, StringComparer.Ordinal)
            .ToArray();

        return new AuthResponseDto
        {
            AccessToken = accessToken.Token,
            RefreshToken = refreshToken,
            AccessTokenExpiresAtUtc = accessToken.ExpiresAtUtc,
            RefreshTokenExpiresAtUtc = refreshTokenExpiresAtUtc,
            UserId = user.Id,
            Email = user.Email,
            EmailVerified = user.EmailVerifiedAtUtc is not null,
            MfaEnabled = user.ProtectedMfaSecret is not null,
            MfaVerified = mfaVerified,
            BusinessOwnerAssuranceRequired = _businessOwnerAccessOptions.RequireVerifiedAccount ||
                effectiveRoles.Contains(nameof(UserRole.SuperAdmin)),
            IsTrustSuspended = user.IsTrustSuspended,
            TenantId = tenantId,
            Roles = effectiveRoles,
            Tenants = tenants
        };
    }

    private static Guid? ResolveTenantSelection(
        Guid? requestedTenantId,
        IReadOnlyCollection<UserRoleAssignment> assignments)
    {
        var availableTenantIds = assignments
            .Where(assignment => assignment.TenantId.HasValue)
            .Select(assignment => assignment.TenantId!.Value)
            .Distinct()
            .ToArray();

        if (requestedTenantId.HasValue)
        {
            ValidateTenantAccess(requestedTenantId, assignments);
            return requestedTenantId;
        }

        return availableTenantIds.Length == 1 ? availableTenantIds[0] : null;
    }

    private static void ValidateTenantAccess(
        Guid? tenantId,
        IReadOnlyCollection<UserRoleAssignment> assignments,
        bool authenticationFailure = false)
    {
        if (tenantId.HasValue && assignments.All(assignment => assignment.TenantId != tenantId))
        {
            if (authenticationFailure)
            {
                throw new AuthenticationFailedException(
                    "The session no longer has access to the selected tenant.");
            }

            throw new ForbiddenException("The user does not have access to the selected tenant.");
        }
    }

    private static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

    private sealed class NoOpPushDeviceService : IPushDeviceService
    {
        public static NoOpPushDeviceService Instance { get; } = new();

        public Task RegisterAsync(
            Guid userId,
            Ayarla.Application.DTOs.Notifications.RegisterPushDeviceDto request,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task UnregisterAsync(
            Guid userId,
            string deviceInstallationId,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
