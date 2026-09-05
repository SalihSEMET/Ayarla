using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Models.Auth;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Authentication;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Persistence.Repositories;
using Ayarla.Infrastructure.Services;
using Ayarla.Infrastructure.Tests;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Tests.Auth;

public sealed class SqlServerAuthSessionIntegrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now =
        new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Refresh_and_sign_out_race_leaves_no_usable_replacement_session()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(
            serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(databaseConnectionString);
            await using var signOutContext = CreateContext(databaseConnectionString);
            await using var refreshContext = CreateContext(databaseConnectionString);
            var signOutRepository = new GatedIdentityRepository(
                new IdentityRepository(signOutContext));
            var signOutService = CreateAuthService(signOutRepository);
            var refreshService = CreateAuthService(new IdentityRepository(refreshContext));

            var signOut = signOutService.RevokeAsync(scenario.RefreshToken);
            await signOutRepository.WaitUntilSessionLoadedAsync();

            AuthResponseDto refreshed;
            try
            {
                refreshed = await refreshService.RefreshAsync(
                    scenario.RefreshToken,
                    Guid.CreateVersion7());
            }
            finally
            {
                signOutRepository.ReleaseSessionLookup();
            }

            await signOut;

            await using var verification = CreateContext(databaseConnectionString);
            var sessions = await verification.AuthSessions
                .AsNoTracking()
                .Where(session => session.FamilyId == scenario.FamilyId)
                .ToListAsync();
            var replacementHash = new RefreshTokenProvider().HashToken(
                refreshed.RefreshToken);
            var replacement = Assert.Single(
                sessions,
                session => session.RefreshTokenHash == replacementHash);

            Assert.Equal(2, sessions.Count);
            Assert.All(sessions, session => Assert.NotNull(session.RevokedAtUtc));
            Assert.DoesNotContain(
                sessions,
                session => session.IsUsable(Now.UtcDateTime.AddSeconds(1)));
            Assert.Equal("Signed out", replacement.RevocationReason);
        }
        finally
        {
            await using var cleanup = CreateContext(databaseConnectionString);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<AuthScenario> InitializeScenarioAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString);
        await context.Database.MigrateAsync();

        var user = new AppUser
        {
            FirstName = "Race",
            LastName = "Test",
            Email = "refresh-race@ayarla.test",
            NormalizedEmail = "REFRESH-RACE@AYARLA.TEST",
            PasswordHash = "integration-test"
        };
        var refreshTokenProvider = new RefreshTokenProvider();
        var refreshToken = refreshTokenProvider.GenerateToken();
        var session = AuthSession.Create(
            user.Id,
            tenantId: null,
            refreshToken.Hash,
            Now.UtcDateTime.AddDays(30));

        context.AddRange(
            user,
            UserRoleAssignment.Create(user.Id, UserRole.Customer),
            session);
        await context.SaveChangesAsync();

        return new AuthScenario(refreshToken.Token, session.FamilyId);
    }

    private static AuthService CreateAuthService(IIdentityRepository repository) =>
        new(
            repository,
            new StubJwtProvider(),
            new RefreshTokenProvider(),
            new JwtOptions
            {
                AccessTokenExpiryMinutes = 15,
                RefreshTokenExpiryDays = 30
            },
            new FixedTimeProvider(Now));

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_Auth_{Guid.NewGuid():N}"
        };
        return builder.ConnectionString;
    }

    private static AppDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString, sqlServer => sqlServer.UseNetTopologySuite())
            .Options;
        return new AppDbContext(options, new TestTenantService());
    }

    private sealed record AuthScenario(string RefreshToken, Guid FamilyId);

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StubJwtProvider : IJwtProvider
    {
        public AccessTokenResult GenerateAccessToken(
            Guid userId,
            string email,
            IReadOnlyCollection<UserRole> roles,
            Guid? tenantId) =>
            new("integration-access-token", Now.UtcDateTime.AddMinutes(15));
    }

    private sealed class TestTenantService : ITenantService
    {
        public Guid? GetTenantId() => null;
    }

    private sealed class GatedIdentityRepository(IIdentityRepository inner)
        : IIdentityRepository
    {
        private readonly TaskCompletionSource<bool> _releaseSessionLookup =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> _sessionLoaded =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<AuthSession?> FindSessionByTokenHashAsync(
            string refreshTokenHash,
            CancellationToken cancellationToken = default)
        {
            var session = await inner.FindSessionByTokenHashAsync(
                refreshTokenHash,
                cancellationToken);
            _sessionLoaded.TrySetResult(true);
            await _releaseSessionLookup.Task.WaitAsync(cancellationToken);
            return session;
        }

        public Task WaitUntilSessionLoadedAsync(CancellationToken cancellationToken = default) =>
            _sessionLoaded.Task.WaitAsync(cancellationToken);

        public void ReleaseSessionLookup() => _releaseSessionLookup.TrySetResult(true);

        public Task<AppUser?> FindUserByNormalizedEmailAsync(
            string normalizedEmail,
            CancellationToken cancellationToken = default) =>
            inner.FindUserByNormalizedEmailAsync(normalizedEmail, cancellationToken);

        public Task<AppUser?> GetUserByIdAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            inner.GetUserByIdAsync(userId, cancellationToken);

        public Task<IReadOnlyList<UserRoleAssignment>> GetRoleAssignmentsAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            inner.GetRoleAssignmentsAsync(userId, cancellationToken);

        public Task AddUserAsync(
            AppUser user,
            CancellationToken cancellationToken = default) =>
            inner.AddUserAsync(user, cancellationToken);

        public Task AddRoleAssignmentAsync(
            UserRoleAssignment roleAssignment,
            CancellationToken cancellationToken = default) =>
            inner.AddRoleAssignmentAsync(roleAssignment, cancellationToken);

        public Task AddSessionAsync(
            AuthSession session,
            CancellationToken cancellationToken = default) =>
            inner.AddSessionAsync(session, cancellationToken);

        public Task RevokeSessionFamilyAsync(
            Guid familyId,
            DateTime revokedAtUtc,
            string reason,
            CancellationToken cancellationToken = default) =>
            inner.RevokeSessionFamilyAsync(
                familyId,
                revokedAtUtc,
                reason,
                cancellationToken);

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            inner.SaveChangesAsync(cancellationToken);
    }
}
