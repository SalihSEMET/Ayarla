using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Ayarla.Application.Interfaces;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.WebAPI.Hubs;
using Ayarla.WebAPI.Realtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ayarla.Architecture.Tests;

// Deferred specifications; malformed/expired claims must fail before a database query.
public sealed class LiveRealtimeSessionContractTests
{
    [Theory]
    [InlineData("sub")]
    [InlineData("session_family")]
    [InlineData("security_revision")]
    [InlineData("exp")]
    public async Task Missing_security_claim_rejects_live_access(string missing)
    {
        await using var services = Services();
        var claims = Claims().Where(x => x.Type != missing);
        var sessions = new LiveRealtimeSessions(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        Assert.False(await sessions.IsActiveAsync(new ClaimsPrincipal(new ClaimsIdentity(claims, "test")), default));
    }

    [Fact]
    public async Task Expired_token_rejects_live_access_and_no_registered_connections_receive_content()
    {
        await using var services = Services();
        var claims = Claims().Where(x => x.Type != "exp").Append(new Claim("exp", "1"));
        var sessions = new LiveRealtimeSessions(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        Assert.False(await sessions.IsActiveAsync(new ClaimsPrincipal(new ClaimsIdentity(claims, "test")), default));
        Assert.Empty(await sessions.RecipientsAsync<NotificationInboxHub>(Guid.NewGuid(), null, default));
    }

    private static Claim[] Claims() => [new(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString()),
        new("session_family", Guid.NewGuid().ToString()), new("security_revision", "0"),
        new("exp", DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds().ToString()), new(ClaimTypes.Role, "Customer")];
    private static ServiceProvider Services() => new ServiceCollection()
        .AddSingleton<ITenantService, NoTenant>()
        .AddDbContext<AppDbContext>(options => options.UseSqlServer("Server=invalid.example;Database=unused;Integrated Security=true;Connect Timeout=1"))
        .BuildServiceProvider();
    private sealed class NoTenant : ITenantService { public Guid? GetTenantId() => null; }
}
