using System.Linq.Expressions;
using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Tests.Auth;

public class RegistrationSecurityTests
{
    [Fact]
    public async Task RegisterAsync_always_creates_a_customer_without_tenant_access()
    {
        var users = new InMemoryRepository<AppUser>();
        var jwtProvider = new CapturingJwtProvider();
        var service = new AuthService(users, jwtProvider, new StubUnitOfWork());

        await service.RegisterAsync(new RegisterDto
        {
            FirstName = "Ada",
            LastName = "Lovelace",
            Email = "ada@example.com",
            Password = "StrongPassword123!"
        });

        var user = Assert.Single(users.Entities);
        Assert.Equal(UserRole.Customer, user.Role);
        Assert.Null(user.TenantId);
        Assert.Equal(nameof(UserRole.Customer), jwtProvider.Role);
        Assert.Null(jwtProvider.TenantId);
        Assert.Null(jwtProvider.TenantSchema);
    }

    [Fact]
    public async Task RegisterBusinessAsync_does_not_convert_a_privileged_account()
    {
        var existingUser = new AppUser
        {
            Email = "admin@example.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("StrongPassword123!"),
            Role = UserRole.SuperAdmin
        };
        var users = new InMemoryRepository<AppUser>(existingUser);
        var service = new BusinessService(
            users,
            new InMemoryRepository<Business>(),
            new StubUnitOfWork(),
            new CapturingJwtProvider(),
            new DbContextOptionsBuilder<AppDbContext>().Options);

        var exception = await Assert.ThrowsAsync<Exception>(() => service.RegisterBusinessAsync(
            new RegisterBusinessDto
            {
                OwnerEmail = existingUser.Email,
                OwnerPassword = "StrongPassword123!"
            }));

        Assert.Equal("This account cannot be converted into a business owner.", exception.Message);
        Assert.Equal(UserRole.SuperAdmin, existingUser.Role);
        Assert.Null(existingUser.TenantId);
    }

    private sealed class InMemoryRepository<T> : IGenericRepository<T> where T : BaseEntity
    {
        public InMemoryRepository(params T[] entities)
        {
            Entities.AddRange(entities);
        }

        public List<T> Entities { get; } = [];

        public Task<T?> GetByIdAsync(Guid id) =>
            Task.FromResult(Entities.SingleOrDefault(entity => entity.Id == id));

        public Task<IEnumerable<T>> GetAllAsync() =>
            Task.FromResult<IEnumerable<T>>(Entities);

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

        public void Delete(T entity)
        {
            Entities.Remove(entity);
        }
    }

    private sealed class StubUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync() => Task.FromResult(1);

        public void Dispose()
        {
        }
    }

    private sealed class CapturingJwtProvider : IJwtProvider
    {
        public string? Role { get; private set; }
        public string? TenantSchema { get; private set; }
        public Guid? TenantId { get; private set; }

        public string GenerateToken(
            Guid userId,
            string email,
            string role,
            string? tenantSchema,
            Guid? tenantId)
        {
            Role = role;
            TenantSchema = tenantSchema;
            TenantId = tenantId;
            return "test-token";
        }
    }
}
