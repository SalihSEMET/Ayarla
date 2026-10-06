using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Models.Chat;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Authentication;

namespace Ayarla.WebAPI.Authentication;

internal static class ClaimsPrincipalExtensions
{
    public static Guid GetRequiredUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(value, out var userId) && userId != Guid.Empty
            ? userId
            : throw new AuthenticationFailedException("A valid user identity is required.");
    }

    public static Guid GetRequiredTenantId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue("tenant_id");
        return Guid.TryParse(value, out var tenantId) && tenantId != Guid.Empty
            ? tenantId
            : throw new ForbiddenException("A valid tenant identity is required.");
    }

    public static ChatActor ToChatActor(this ClaimsPrincipal principal, BusinessOwnerAccessOptions? options = null)
    {
        var roles = principal.FindAll(ClaimTypes.Role)
            .Select(claim => Enum.TryParse<UserRole>(claim.Value, out var role) ? role : (UserRole?)null)
            .Where(role => role.HasValue)
            .Select(role => role!.Value)
            .Distinct()
            .ToArray();
        var tenantClaim = principal.FindFirstValue("tenant_id");
        var accessOptions = options ?? new BusinessOwnerAccessOptions();
        if (accessOptions.RequiresAssurance(roles.Contains(UserRole.BusinessOwner), roles.Contains(UserRole.SuperAdmin)) &&
            (principal.FindFirstValue("email_verified") != "true" || principal.FindFirstValue("amr") != "mfa"))
            throw new ForbiddenException("İşletme mesajlaşması için doğrulanmış e-posta ve MFA gerekli.");
        var tenantId = Guid.TryParse(tenantClaim, out var parsedTenantId) && parsedTenantId != Guid.Empty
            ? parsedTenantId
            : (Guid?)null;
        return new ChatActor(principal.GetRequiredUserId(), tenantId, roles);
    }
}
