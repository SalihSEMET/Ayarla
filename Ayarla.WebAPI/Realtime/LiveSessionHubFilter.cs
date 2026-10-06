using System.Collections.Concurrent;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Authentication;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.WebAPI.Realtime;

// Single-process registry, just like presence and QR subscriptions. Never retain tokens.
public sealed class LiveRealtimeSessions(IServiceScopeFactory scopes, TimeProvider time,
    BusinessOwnerAccessOptions? businessOwnerAccessOptions = null)
{
    private readonly BusinessOwnerAccessOptions _businessOwnerAccessOptions = businessOwnerAccessOptions ?? new();
    private sealed record Connection(Type Hub, HubCallerContext Caller);
    private readonly ConcurrentDictionary<string, Connection> _connections = new();

    public void Add(Type hub, HubCallerContext caller) => _connections[caller.ConnectionId] = new(hub, caller);
    public void Remove(string id) => _connections.TryRemove(id, out _);

    public async Task<bool> IsActiveAsync(ClaimsPrincipal? principal, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await IsActiveAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), principal, ct);
    }

    public async Task<IReadOnlyList<string>> RecipientsAsync<T>(Guid? userId, Guid? tenantId, CancellationToken ct) where T : Hub
    {
        var candidates = _connections.Values.Where(x => x.Hub == typeof(T) &&
            (userId == null || x.Caller.User?.FindFirstValue(JwtRegisteredClaimNames.Sub) == userId.ToString()) &&
            (tenantId == null || x.Caller.User?.FindFirstValue("tenant_id") == tenantId.ToString())).ToArray();
        if (candidates.Length == 0) return [];
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var result = new List<string>();
        foreach (var connection in candidates)
        {
            if (!connection.Caller.ConnectionAborted.IsCancellationRequested && await IsActiveAsync(db, connection.Caller.User, ct))
                result.Add(connection.Caller.ConnectionId);
            else
            {
                Remove(connection.Caller.ConnectionId);
                connection.Caller.Abort();
            }
        }
        return result;
    }

    private async Task<bool> IsActiveAsync(AppDbContext db, ClaimsPrincipal? principal, CancellationToken ct)
    {
        if (principal?.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId) || userId == Guid.Empty ||
            !Guid.TryParse(principal.FindFirstValue("session_family"), out var family) || family == Guid.Empty ||
            !long.TryParse(principal.FindFirstValue("security_revision"), NumberStyles.None, CultureInfo.InvariantCulture, out var revision) ||
            !long.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Exp), out var expires) ||
            expires <= time.GetUtcNow().ToUnixTimeSeconds()) return false;
        var now = time.GetUtcNow().UtcDateTime;
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == userId, ct);
        var mfa = principal.FindFirstValue("amr") == "mfa";
        if (user is null || user.IsTrustSuspended || user.SecurityRevision != revision ||
            await db.RevokedSessionFamilies.AnyAsync(x => x.FamilyId == family, ct) ||
            !await db.AuthSessions.AnyAsync(x => x.UserId == userId && x.FamilyId == family &&
                x.SecurityRevision == revision && x.RevokedAtUtc == null && x.ExpiresAtUtc > now && (!mfa || x.MfaVerified), ct)) return false;
        Guid? tenant = Guid.TryParse(principal.FindFirstValue("tenant_id"), out var parsed) ? parsed : null;
        var roles = await db.UserRoleAssignments.AsNoTracking().Where(x => x.UserId == userId &&
            (x.TenantId == null || x.TenantId == tenant)).Select(x => x.Role.ToString()).ToListAsync(ct);
        var claimedRoles = principal.FindAll(ClaimTypes.Role).Select(x => x.Value).ToArray();
        if (claimedRoles.Length == 0 || claimedRoles.Any(x => !roles.Contains(x))) return false;
        if (_businessOwnerAccessOptions.RequiresAssurance(claimedRoles.Contains(nameof(UserRole.BusinessOwner)),
                claimedRoles.Contains(nameof(UserRole.SuperAdmin))))
            return user.EmailVerifiedAtUtc != null && user.ProtectedMfaSecret != null && mfa;
        return true;
    }
}

public sealed class LiveSessionHubFilter(LiveRealtimeSessions sessions) : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext context, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        await EnsureAsync(context.Context);
        return await next(context);
    }

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        await EnsureAsync(context.Context);
        sessions.Add(context.Hub.GetType(), context.Context);
        try { await next(context); }
        catch { sessions.Remove(context.Context.ConnectionId); throw; }
    }

    public async Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next)
    {
        sessions.Remove(context.Context.ConnectionId);
        await next(context, exception);
    }

    private async Task EnsureAsync(HubCallerContext caller)
    {
        if (await sessions.IsActiveAsync(caller.User, caller.ConnectionAborted)) return;
        caller.Abort();
        throw new HubException("Session is no longer active. Sign in again.");
    }
}
