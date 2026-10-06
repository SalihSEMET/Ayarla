using System.Security.Claims;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace Ayarla.Architecture.Tests;

public sealed class AuthorizationPolicyTests
{
    private static readonly Guid TenantId = Guid.CreateVersion7();

    [Theory]
    [InlineData(AuthorizationPolicies.BusinessOwner, UserRole.BusinessOwner, true, true)]
    [InlineData(AuthorizationPolicies.BusinessOwner, UserRole.BusinessOwner, false, false)]
    [InlineData(AuthorizationPolicies.BusinessOwner, UserRole.Employee, true, false)]
    [InlineData(AuthorizationPolicies.QueueStaff, UserRole.BusinessOwner, true, true)]
    [InlineData(AuthorizationPolicies.AppointmentStaff, UserRole.BusinessOwner, true, true)]
    [InlineData(AuthorizationPolicies.PlatformAdmin, UserRole.SuperAdmin, false, false)]
    public async Task Relaxed_owner_access_preserves_role_tenant_and_admin_guards(string policy,
        UserRole role, bool includeTenant, bool expectedSuccess)
    {
        await using var services = new ServiceCollection().AddLogging()
            .AddAyarlaAuthorization(new BusinessOwnerAccessOptions { RequireVerifiedAccount = false })
            .BuildServiceProvider();
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var principal = CreatePrincipal(role, includeTenant ? TenantId.ToString() : null);
        var identity = (ClaimsIdentity)principal.Identity!;
        foreach (var claim in identity.Claims.Where(x => x.Type is "email_verified" or "amr").ToArray())
            identity.RemoveClaim(claim);

        var result = await authorization.AuthorizeAsync(principal, resource: null, policy);

        Assert.Equal(expectedSuccess, result.Succeeded);
    }

    [Fact]
    public async Task Relaxed_owner_access_does_not_relax_combined_admin_owner_sessions()
    {
        await using var services = new ServiceCollection().AddLogging()
            .AddAyarlaAuthorization(new BusinessOwnerAccessOptions { RequireVerifiedAccount = false })
            .BuildServiceProvider();
        var principal = CreatePrincipal(UserRole.BusinessOwner, TenantId.ToString());
        var identity = (ClaimsIdentity)principal.Identity!;
        foreach (var claim in identity.Claims.Where(x => x.Type is "email_verified" or "amr").ToArray())
            identity.RemoveClaim(claim);
        identity.AddClaim(new Claim(ClaimTypes.Role, nameof(UserRole.SuperAdmin)));

        Assert.False((await services.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(principal, null, AuthorizationPolicies.BusinessOwner)).Succeeded);
    }

    [Theory]
    [InlineData(AuthorizationPolicies.PlatformAdmin, UserRole.SuperAdmin, false, true)]
    [InlineData(AuthorizationPolicies.PlatformAdmin, UserRole.BusinessOwner, true, false)]
    [InlineData(AuthorizationPolicies.BusinessOwner, UserRole.BusinessOwner, true, true)]
    [InlineData(AuthorizationPolicies.BusinessOwner, UserRole.BusinessOwner, false, false)]
    [InlineData(AuthorizationPolicies.BusinessOwner, UserRole.Employee, true, false)]
    [InlineData(AuthorizationPolicies.Employee, UserRole.Employee, true, true)]
    [InlineData(AuthorizationPolicies.Employee, UserRole.Employee, false, false)]
    [InlineData(AuthorizationPolicies.Customer, UserRole.Customer, false, true)]
    [InlineData(AuthorizationPolicies.Customer, UserRole.BusinessOwner, true, false)]
    [InlineData(AuthorizationPolicies.QueueStaff, UserRole.BusinessOwner, true, true)]
    [InlineData(AuthorizationPolicies.QueueStaff, UserRole.Employee, true, true)]
    [InlineData(AuthorizationPolicies.QueueStaff, UserRole.Employee, false, false)]
    [InlineData(AuthorizationPolicies.QueueStaff, UserRole.Customer, true, false)]
    public async Task Policies_enforce_role_and_tenant_scope(
        string policy,
        UserRole role,
        bool includeTenant,
        bool expectedSuccess)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddAyarlaAuthorization()
            .BuildServiceProvider();
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var principal = CreatePrincipal(role, includeTenant ? TenantId.ToString() : null);

        var result = await authorization.AuthorizeAsync(principal, resource: null, policy);

        Assert.Equal(expectedSuccess, result.Succeeded);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Tenant_scoped_policies_reject_invalid_tenant_claims(string tenantClaim)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddAyarlaAuthorization()
            .BuildServiceProvider();
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var principal = CreatePrincipal(UserRole.BusinessOwner, tenantClaim);

        var result = await authorization.AuthorizeAsync(
            principal,
            resource: null,
            AuthorizationPolicies.BusinessOwner);

        Assert.False(result.Succeeded);
    }

    private static ClaimsPrincipal CreatePrincipal(UserRole role, string? tenantId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.CreateVersion7().ToString()),
            new(ClaimTypes.Role, role.ToString())
        };
        claims.Add(new Claim("email_verified", "true"));
        claims.Add(new Claim("amr", "mfa"));
        if (tenantId is not null)
        {
            claims.Add(new Claim("tenant_id", tenantId));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    [Theory]
    [InlineData(AuthorizationPolicies.PlatformAdmin, UserRole.SuperAdmin, false, false)]
    [InlineData(AuthorizationPolicies.PlatformAdmin, UserRole.SuperAdmin, true, false)]
    [InlineData(AuthorizationPolicies.BusinessOwner, UserRole.BusinessOwner, false, true)]
    [InlineData(AuthorizationPolicies.BusinessOwner, UserRole.BusinessOwner, true, false)]
    [InlineData(AuthorizationPolicies.QueueStaff, UserRole.BusinessOwner, false, false)]
    [InlineData(AuthorizationPolicies.AppointmentStaff, UserRole.BusinessOwner, false, false)]
    public async Task Privileged_operations_require_verified_email_and_mfa(string policy, UserRole role,
        bool verifiedEmail, bool verifiedMfa)
    {
        await using var services = new ServiceCollection().AddLogging().AddAyarlaAuthorization().BuildServiceProvider();
        var principal = CreatePrincipal(role, TenantId.ToString());
        var identity = (ClaimsIdentity)principal.Identity!;
        if (!verifiedEmail) identity.RemoveClaim(identity.FindFirst("email_verified"));
        if (!verifiedMfa) identity.RemoveClaim(identity.FindFirst("amr"));
        var result = await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(principal, null, policy);
        Assert.False(result.Succeeded);
    }
}
