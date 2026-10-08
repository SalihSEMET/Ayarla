using Ayarla.Application.Exceptions;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.WebAPI.Authentication;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.WebAPI.Middleware;

// Suspended accounts can still sign in, recover credentials and appeal; operational access is denied.
public sealed class TrustSuspensionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, AppDbContext db)
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var id = http.User.GetRequiredUserId();
            var suspended = await db.Users.AsNoTracking().AnyAsync(x => x.Id == id && x.IsTrustSuspended, http.RequestAborted);
            if (suspended && !AllowsSuspendedAccess(http.Request.Path, http.Request.Method))
                throw new ForbiddenException("Hesabın askıya alındı. Güven merkezi üzerinden kararı inceleyebilir ve itiraz edebilirsin.");
        }
        await next(http);
    }

    public static bool AllowsSuspendedAccess(PathString path, string method)
    {
        if (path.StartsWithSegments("/api/v1", out var remaining)) path = new PathString("/api").Add(remaining);
        var appealAccess = (path == "/api/trust-center/reports" || path == "/api/trust-center/reports/page") && HttpMethods.IsGet(method) ||
            path.StartsWithSegments("/api/trust-center/reports") && path.Value!.EndsWith("/appeal", StringComparison.Ordinal) && HttpMethods.IsPost(method);
        return path.StartsWithSegments("/api/account-security") || path.StartsWithSegments("/api/auth") || appealAccess;
    }
}
