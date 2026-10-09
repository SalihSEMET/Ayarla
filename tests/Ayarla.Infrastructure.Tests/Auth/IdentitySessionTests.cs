using System.Linq.Expressions;
using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.Auth;
using Ayarla.Application.Models.BusinessLocation;
using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Authentication;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Tests.Auth;

public class IdentitySessionTests
{
    private sealed class NoTenant : ITenantService { public Guid? GetTenantId() => null; }
    private sealed class PasswordGuardSecurity : IAccountSecurityService
    {
        public void QueueInitialEmailVerification(AppUser user) { }
        public Task<bool> VerifyLoginAsync(AppUser user, string password, string? mfaCode, CancellationToken ct)
        {
            if (!BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
                throw new AuthenticationFailedException("This email address is registered, but the password is incorrect.");
            return Task.FromResult(false);
        }
        public Task EnsureSessionAsync(AuthSession session, AppUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<T> ExecuteSessionRefreshAsync<T>(AuthSession session, Func<CancellationToken, Task<T>> refresh, CancellationToken ct) => refresh(ct);
        public Task RevokeFamilyAsync(Guid userId, Guid familyId, CancellationToken ct) => throw new NotSupportedException();
        public Task<AuthSession> GetActiveFamilyAsync(Guid userId, Guid familyId, CancellationToken ct) => throw new NotSupportedException();
    }
    private static readonly DateTimeOffset Now = new(2026, 8, 19, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RegisterAsync_creates_customer_role_and_refresh_session()
    {
        var repository = new InMemoryIdentityRepository();
        var jwtProvider = new CapturingJwtProvider(Now.UtcDateTime.AddMinutes(15));
        var service = CreateAuthService(repository, jwtProvider);

        var response = await service.RegisterAsync(new RegisterDto
        {
            FirstName = "Ada",
            LastName = "Lovelace",
            Email = "Ada@Example.com",
            Password = "StrongPassword123!"
        });

        var user = Assert.Single(repository.Users);
        var role = Assert.Single(repository.RoleAssignments);
        var session = Assert.Single(repository.Sessions);
        Assert.Equal("ADA@EXAMPLE.COM", user.NormalizedEmail);
        Assert.Equal(UserRole.Customer, role.Role);
        Assert.Null(role.TenantId);
        Assert.Contains(nameof(UserRole.Customer), response.Roles);
        Assert.False(string.IsNullOrWhiteSpace(response.RefreshToken));
        Assert.True(session.IsUsable(Now.UtcDateTime));
        Assert.Null(jwtProvider.TenantId);
    }

    [Fact]
    public async Task LoginAsync_rejects_tenant_without_membership()
    {
        var user = CreateUser("owner@example.com");
        var repository = new InMemoryIdentityRepository(user);
        repository.RoleAssignments.Add(UserRoleAssignment.Create(user.Id, UserRole.Customer));
        repository.RoleAssignments.Add(UserRoleAssignment.Create(
            user.Id,
            UserRole.BusinessOwner,
            Guid.CreateVersion7()));
        var service = CreateAuthService(repository);

        await Assert.ThrowsAsync<ForbiddenException>(() => service.LoginAsync(new LoginDto
        {
            Email = user.Email,
            Password = "StrongPassword123!",
            TenantId = Guid.CreateVersion7()
        }));

        Assert.Empty(repository.Sessions);
    }

    [Fact]
    public async Task Tenant_session_contains_only_global_and_selected_tenant_roles()
    {
        var user = CreateUser("multi-tenant@example.com");
        var ownerTenantId = Guid.CreateVersion7();
        var employeeTenantId = Guid.CreateVersion7();
        var repository = new InMemoryIdentityRepository(user);
        repository.RoleAssignments.Add(UserRoleAssignment.Create(user.Id, UserRole.Customer));
        repository.RoleAssignments.Add(UserRoleAssignment.Create(
            user.Id,
            UserRole.BusinessOwner,
            ownerTenantId));
        repository.RoleAssignments.Add(UserRoleAssignment.Create(
            user.Id,
            UserRole.Employee,
            employeeTenantId));
        var jwtProvider = new CapturingJwtProvider(Now.UtcDateTime.AddMinutes(15));
        var service = CreateAuthService(repository, jwtProvider);

        var response = await service.CreateSessionAsync(user.Id, ownerTenantId);

        Assert.Equal(ownerTenantId, jwtProvider.TenantId);
        Assert.Equal(
            [UserRole.BusinessOwner, UserRole.Customer],
            jwtProvider.Roles.OrderBy(role => role).ToArray());
        Assert.Equal(
            [nameof(UserRole.BusinessOwner), nameof(UserRole.Customer)],
            response.Roles);
        Assert.DoesNotContain(nameof(UserRole.Employee), response.Roles);
    }

    [Fact]
    public async Task RefreshAsync_rotates_token_and_different_attempt_reuse_revokes_session_family()
    {
        var repository = new InMemoryIdentityRepository();
        var service = CreateAuthService(repository);
        var registration = await service.RegisterAsync(new RegisterDto
        {
            FirstName = "Grace",
            LastName = "Hopper",
            Email = "grace@example.com",
            Password = "StrongPassword123!"
        });
        var originalSession = Assert.Single(repository.Sessions);

        var refreshed = await service.RefreshAsync(
            registration.RefreshToken,
            Guid.CreateVersion7());

        Assert.NotEqual(registration.RefreshToken, refreshed.RefreshToken);
        Assert.Equal("Rotated", originalSession.RevocationReason);
        Assert.Equal(2, repository.Sessions.Count);
        Assert.Equal(originalSession.FamilyId, repository.Sessions[1].FamilyId);
        Assert.True(repository.Sessions[1].IsUsable(Now.UtcDateTime));

        await Assert.ThrowsAsync<AuthenticationFailedException>(() =>
            service.RefreshAsync(registration.RefreshToken, Guid.CreateVersion7()));

        Assert.All(repository.Sessions, session => Assert.NotNull(session.RevokedAtUtc));
    }

    [Fact]
    public async Task RefreshAsync_replays_the_same_attempt_without_revoking_the_replacement()
    {
        var repository = new InMemoryIdentityRepository();
        var jwtProvider = new CapturingJwtProvider(Now.UtcDateTime.AddMinutes(15));
        var service = CreateAuthService(repository, jwtProvider);
        var registration = await service.RegisterAsync(new RegisterDto
        {
            FirstName = "Dorothy",
            LastName = "Vaughan",
            Email = "dorothy@example.com",
            Password = "StrongPassword123!"
        });
        var refreshAttemptId = Guid.CreateVersion7();

        var refreshed = await service.RefreshAsync(
            registration.RefreshToken,
            refreshAttemptId);
        var replayed = await service.RefreshAsync(
            registration.RefreshToken,
            refreshAttemptId);

        Assert.Equal(refreshed.RefreshToken, replayed.RefreshToken);
        Assert.Equal(refreshed.RefreshTokenExpiresAtUtc, replayed.RefreshTokenExpiresAtUtc);
        Assert.Equal(2, repository.Sessions.Count);
        Assert.Equal(refreshAttemptId, repository.Sessions[0].RefreshAttemptId);
        Assert.Null(repository.Sessions[1].RevokedAtUtc);
        Assert.True(repository.Sessions[1].IsUsable(Now.UtcDateTime));
        Assert.Equal(3, jwtProvider.GenerationCount);
    }

    [Fact]
    public async Task RevokeAsync_revokes_the_replacement_when_called_with_a_rotated_parent()
    {
        var repository = new InMemoryIdentityRepository();
        var service = CreateAuthService(repository);
        var registration = await service.RegisterAsync(new RegisterDto
        {
            FirstName = "Margaret",
            LastName = "Hamilton",
            Email = "margaret@example.com",
            Password = "StrongPassword123!"
        });
        await service.RefreshAsync(registration.RefreshToken, Guid.CreateVersion7());

        await service.RevokeAsync(registration.RefreshToken);

        Assert.Equal(2, repository.Sessions.Count);
        Assert.All(repository.Sessions, session => Assert.NotNull(session.RevokedAtUtc));
        Assert.Equal("Signed out", repository.Sessions[1].RevocationReason);
    }

    [Fact]
    public async Task RefreshAsync_surfaces_concurrent_rotation_as_retryable_concurrency()
    {
        var repository = new InMemoryIdentityRepository();
        var service = CreateAuthService(repository);
        var registration = await service.RegisterAsync(new RegisterDto
        {
            FirstName = "Katherine",
            LastName = "Johnson",
            Email = "katherine@example.com",
            Password = "StrongPassword123!"
        });
        repository.FailNextSaveWithConcurrency = true;

        var exception = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            service.RefreshAsync(registration.RefreshToken, Guid.CreateVersion7()));

        Assert.Null(exception.InnerException);
    }

    [Fact]
    public async Task RefreshAsync_rejects_an_empty_attempt_id()
    {
        var repository = new InMemoryIdentityRepository();
        var service = CreateAuthService(repository);
        var registration = await service.RegisterAsync(new RegisterDto
        {
            FirstName = "Mary",
            LastName = "Jackson",
            Email = "mary@example.com",
            Password = "StrongPassword123!"
        });

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.RefreshAsync(registration.RefreshToken, Guid.Empty));

        Assert.Contains("RefreshAttemptId", exception.Errors.Keys);
    }

    [Fact]
    public async Task Business_registration_does_not_convert_non_customer_account()
    {
        var user = CreateUser("admin@example.com");
        var identityRepository = new InMemoryIdentityRepository(user);
        identityRepository.RoleAssignments.Add(UserRoleAssignment.Create(user.Id, UserRole.SuperAdmin));
        var service = CreateBusinessService(identityRepository);

        var exception = await Assert.ThrowsAsync<ForbiddenException>(() =>
            service.RegisterBusinessAsync(new RegisterBusinessDto
            {
                OwnerEmail = user.Email,
                OwnerPassword = "StrongPassword123!",
                BusinessName = "Admin Salon",
                Category = "barber",
                ProvinceId = 34,
                DistrictId = 1103,
                NeighborhoodId = 40139,
                Street = "Test Street",
                AddressDetail = "No 1",
                LocationVerificationToken = "verified-location-token"
            }));

        Assert.Equal(
            "Only a customer account can create a business through self-service registration.",
            exception.Message);
        Assert.DoesNotContain(
            identityRepository.RoleAssignments,
            assignment => assignment.Role == UserRole.BusinessOwner);
    }

    [Fact]
    public async Task Business_registration_rejects_an_incorrect_existing_account_password()
    {
        var user = CreateUser("customer@example.com");
        var identityRepository = new InMemoryIdentityRepository(user);
        identityRepository.RoleAssignments.Add(UserRoleAssignment.Create(user.Id, UserRole.Customer));
        var service = CreateBusinessService(identityRepository);

        var exception = await Assert.ThrowsAsync<AuthenticationFailedException>(() =>
            service.RegisterBusinessAsync(new RegisterBusinessDto
            {
                OwnerEmail = user.Email,
                OwnerPassword = "IncorrectPassword123!",
                BusinessName = "Customer Salon",
                Category = "barber",
                ProvinceId = 34,
                DistrictId = 1103,
                NeighborhoodId = 40139,
                Street = "Test Street",
                AddressDetail = "No 1",
                LocationVerificationToken = "verified-location-token"
            }));

        Assert.Equal(
            "This email address is registered, but the password is incorrect.",
            exception.Message);
        Assert.DoesNotContain(
            identityRepository.RoleAssignments,
            assignment => assignment.Role == UserRole.BusinessOwner);
    }

    [Fact]
    public async Task Business_registration_rejects_an_existing_business_owner()
    {
        var user = CreateUser("owner@example.com");
        var identityRepository = new InMemoryIdentityRepository(user);
        identityRepository.RoleAssignments.Add(UserRoleAssignment.Create(user.Id, UserRole.Customer));
        identityRepository.RoleAssignments.Add(UserRoleAssignment.Create(
            user.Id,
            UserRole.BusinessOwner,
            Guid.CreateVersion7()));
        var service = CreateBusinessService(identityRepository);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.RegisterBusinessAsync(new RegisterBusinessDto
            {
                OwnerEmail = user.Email,
                OwnerPassword = "StrongPassword123!",
                BusinessName = "Second Salon",
                Category = "barber",
                ProvinceId = 34,
                DistrictId = 1103,
                NeighborhoodId = 40139,
                Street = "Test Street",
                AddressDetail = "No 1",
                LocationVerificationToken = "verified-location-token"
            }));

        Assert.Equal("This user already owns a tenant.", exception.Message);
        Assert.Single(
            identityRepository.RoleAssignments,
            assignment => assignment.Role == UserRole.BusinessOwner);
    }

    private static BusinessService CreateBusinessService(
        InMemoryIdentityRepository identityRepository) =>
        new(
            identityRepository,
            new InMemoryRepository<Tenant>(),
            new InMemoryRepository<Business>(),
            new StubUnitOfWork(),
            CreateAuthService(identityRepository),
            new StubBusinessLocationVerificationService(),
            new Ayarla.Infrastructure.Persistence.Contexts.AppDbContext(
                new Microsoft.EntityFrameworkCore.DbContextOptions<Ayarla.Infrastructure.Persistence.Contexts.AppDbContext>(), new NoTenant()),
            new PasswordGuardSecurity());

    private static AuthService CreateAuthService(
        InMemoryIdentityRepository repository,
        CapturingJwtProvider? jwtProvider = null)
    {
        return new AuthService(
            repository,
            jwtProvider ?? new CapturingJwtProvider(Now.UtcDateTime.AddMinutes(15)),
            new RefreshTokenProvider(),
            new JwtOptions
            {
                AccessTokenExpiryMinutes = 15,
                RefreshTokenExpiryDays = 30
            },
            new FixedTimeProvider(Now));
    }

    private static AppUser CreateUser(string email) =>
        new()
        {
            FirstName = "Test",
            LastName = "User",
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("StrongPassword123!")
        };

    private sealed class InMemoryIdentityRepository : IIdentityRepository
    {
        public InMemoryIdentityRepository(params AppUser[] users)
        {
            Users.AddRange(users);
        }

        public List<AppUser> Users { get; } = [];
        public List<UserRoleAssignment> RoleAssignments { get; } = [];
        public List<AuthSession> Sessions { get; } = [];
        public bool FailNextSaveWithConcurrency { get; set; }

        public Task<AppUser?> FindUserByNormalizedEmailAsync(
            string normalizedEmail,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.SingleOrDefault(user => user.NormalizedEmail == normalizedEmail));

        public Task<AppUser?> GetUserByIdAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.SingleOrDefault(user => user.Id == userId));

        public Task<IReadOnlyList<UserRoleAssignment>> GetRoleAssignmentsAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<UserRoleAssignment>>(
                RoleAssignments.Where(role => role.UserId == userId).ToList());

        public Task<AuthSession?> FindSessionByTokenHashAsync(
            string refreshTokenHash,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Sessions.SingleOrDefault(
                session => session.RefreshTokenHash == refreshTokenHash));

        public Task AddUserAsync(AppUser user, CancellationToken cancellationToken = default)
        {
            Users.Add(user);
            return Task.CompletedTask;
        }

        public Task AddRoleAssignmentAsync(
            UserRoleAssignment roleAssignment,
            CancellationToken cancellationToken = default)
        {
            RoleAssignments.Add(roleAssignment);
            return Task.CompletedTask;
        }

        public Task AddSessionAsync(AuthSession session, CancellationToken cancellationToken = default)
        {
            Sessions.Add(session);
            return Task.CompletedTask;
        }

        public Task RevokeSessionFamilyAsync(
            Guid familyId,
            DateTime revokedAtUtc,
            string reason,
            CancellationToken cancellationToken = default)
        {
            foreach (var session in Sessions.Where(session => session.FamilyId == familyId))
            {
                session.Revoke(revokedAtUtc, reason);
            }

            return Task.CompletedTask;
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (FailNextSaveWithConcurrency)
            {
                FailNextSaveWithConcurrency = false;
                throw new DbUpdateConcurrencyException();
            }

            return Task.FromResult(1);
        }
    }

    private sealed class InMemoryRepository<T> : IGenericRepository<T> where T : BaseEntity
    {
        public List<T> Entities { get; } = [];

        public Task<T?> GetByIdAsync(Guid id) =>
            Task.FromResult(Entities.SingleOrDefault(entity => entity.Id == id));

        public Task<IEnumerable<T>> GetAllAsync() => Task.FromResult<IEnumerable<T>>(Entities);

        public Task<IEnumerable<T>> FindAsync(Expression<Func<T, bool>> predicate) =>
            Task.FromResult<IEnumerable<T>>(Entities.Where(predicate.Compile()).ToList());

        public Task AddAsync(T entity)
        {
            Entities.Add(entity);
            return Task.CompletedTask;
        }

        public void Update(T entity)
        {
        }

        public void Delete(T entity) => Entities.Remove(entity);
    }

    private sealed class StubUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync() => Task.FromResult(1);
        public void Dispose()
        {
        }
    }

    private sealed class StubBusinessLocationVerificationService
        : IBusinessLocationVerificationService
    {
        public VerifiedBusinessLocation ReadApplicationBoundLocation(string token, Guid applicationId, string ownerEmail,
            int provinceId, int districtId, int neighborhoodId, string street, string addressDetail) =>
            new("İstanbul", "Adalar", "Burgazada", 40.879, 29.07, "Europe/Istanbul", applicationId, Guid.NewGuid());
        public Task<Ayarla.Application.DTOs.BusinessLocation.BusinessLocationVerificationDto>
            VerifyAsync(
                Ayarla.Application.DTOs.BusinessLocation.VerifyBusinessLocationDto request,
                CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public VerifiedBusinessLocation ReadVerifiedLocation(
            string verificationToken,
            int provinceId,
            int districtId,
            int neighborhoodId,
            string street,
            string addressDetail) =>
            new("İstanbul", "Adalar", "Burgazada", 40.879, 29.07, "Europe/Istanbul");
    }

    private sealed class CapturingJwtProvider : IJwtProvider
    {
        private readonly DateTime _expiresAtUtc;

        public CapturingJwtProvider(DateTime expiresAtUtc)
        {
            _expiresAtUtc = expiresAtUtc;
        }

        public Guid? TenantId { get; private set; }
        public IReadOnlyCollection<UserRole> Roles { get; private set; } = Array.Empty<UserRole>();
        public int GenerationCount { get; private set; }

        public AccessTokenResult GenerateAccessToken(
            Guid userId,
            string email,
            IReadOnlyCollection<UserRole> roles,
            Guid? tenantId)
        {
            GenerationCount++;
            TenantId = tenantId;
            Roles = roles;
            return new AccessTokenResult("test-access-token", _expiresAtUtc);
        }
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
