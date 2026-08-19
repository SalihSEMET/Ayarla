using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Authentication;

namespace Ayarla.Infrastructure.Tests.Auth;

public class TokenProviderTests
{
    [Fact]
    public void Access_token_contains_roles_and_tenant_without_storage_schema()
    {
        var now = new DateTimeOffset(2026, 8, 19, 20, 0, 0, TimeSpan.Zero);
        var tenantId = Guid.CreateVersion7();
        var provider = new JwtProvider(
            new JwtOptions
            {
                SecretKey = "a-test-secret-key-that-is-at-least-32-bytes-long",
                Issuer = "AyarlaTests",
                Audience = "AyarlaTestClients",
                AccessTokenExpiryMinutes = 15
            },
            new FixedTimeProvider(now));

        var result = provider.GenerateAccessToken(
            Guid.CreateVersion7(),
            "owner@example.com",
            [UserRole.Customer, UserRole.BusinessOwner],
            tenantId);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(result.Token);

        Assert.Equal(now.UtcDateTime.AddMinutes(15), result.ExpiresAtUtc);
        Assert.Contains(token.Claims, claim =>
            claim.Type == ClaimTypes.Role && claim.Value == nameof(UserRole.Customer));
        Assert.Contains(token.Claims, claim =>
            claim.Type == ClaimTypes.Role && claim.Value == nameof(UserRole.BusinessOwner));
        Assert.Contains(token.Claims, claim => claim.Type == "tenant_id" && claim.Value == tenantId.ToString());
        Assert.DoesNotContain(token.Claims, claim => claim.Type == "tenant_schema");
    }

    [Fact]
    public void Refresh_token_provider_returns_random_token_and_sha256_hash()
    {
        var provider = new RefreshTokenProvider();

        var first = provider.GenerateToken();
        var second = provider.GenerateToken();

        Assert.NotEqual(first.Token, second.Token);
        Assert.NotEqual(first.Token, first.Hash);
        Assert.Equal(64, first.Hash.Length);
        Assert.Equal(first.Hash, provider.HashToken(first.Token));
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
