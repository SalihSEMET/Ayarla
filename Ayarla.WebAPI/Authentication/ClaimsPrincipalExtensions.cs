using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Ayarla.WebAPI.Authentication;

internal static class ClaimsPrincipalExtensions
{
    public static Guid GetRequiredUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(value, out var userId) && userId != Guid.Empty
            ? userId
            : throw new UnauthorizedAccessException("A valid user identity is required.");
    }

    public static Guid GetRequiredTenantId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue("tenant_id");
        return Guid.TryParse(value, out var tenantId) && tenantId != Guid.Empty
            ? tenantId
            : throw new UnauthorizedAccessException("A valid tenant identity is required.");
    }
}
