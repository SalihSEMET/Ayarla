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
            var path = http.Request.Path;
            var appealAccess = path == "/api/trust-center/reports" && HttpMethods.IsGet(http.Request.Method) ||
                path.StartsWithSegments("/api/trust-center/reports") && path.Value!.EndsWith("/appeal", StringComparison.Ordinal) && HttpMethods.IsPost(http.Request.Method);
            if (suspended && !path.StartsWithSegments("/api/account-security") &&
                !path.StartsWithSegments("/api/auth") && !appealAccess)
                throw new ForbiddenException("Hesabın askıya alındı. Güven merkezi üzerinden kararı inceleyebilir ve itiraz edebilirsin.");
        }
        await next(http);
    }
}
