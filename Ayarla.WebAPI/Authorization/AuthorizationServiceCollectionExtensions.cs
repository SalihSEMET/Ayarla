using System.Security.Claims;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace Ayarla.WebAPI.Authorization;

public static class AuthorizationServiceCollectionExtensions
{
    public static IServiceCollection AddAyarlaAuthorization(this IServiceCollection services,
        BusinessOwnerAccessOptions? businessOwnerAccessOptions = null)
    {
        var accessOptions = businessOwnerAccessOptions ?? new BusinessOwnerAccessOptions();
        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();

            options.AddPolicy(AuthorizationPolicies.PlatformAdmin, policy =>
                policy.RequireRole(nameof(UserRole.SuperAdmin))
                    .RequireAssertion(context => HasPrivilegedAssurance(context, accessOptions)));
            options.AddPolicy(AuthorizationPolicies.BusinessOwner, policy =>
                policy.RequireRole(nameof(UserRole.BusinessOwner))
                    .RequireAssertion(context => HasPrivilegedAssurance(context, accessOptions))
                    .RequireAssertion(HasValidTenantScope));
            options.AddPolicy(AuthorizationPolicies.Employee, policy =>
                policy.RequireRole(nameof(UserRole.Employee))
                    .RequireAssertion(HasValidTenantScope));
            options.AddPolicy(AuthorizationPolicies.Customer, policy =>
                policy.RequireRole(nameof(UserRole.Customer)));
            options.AddPolicy(AuthorizationPolicies.QueueStaff, policy =>
                policy.RequireRole(nameof(UserRole.BusinessOwner), nameof(UserRole.Employee))
                    .RequireAssertion(context => HasPrivilegedAssurance(context, accessOptions))
                    .RequireAssertion(HasValidTenantScope));
            options.AddPolicy(AuthorizationPolicies.AppointmentStaff, policy =>
                policy.RequireRole(nameof(UserRole.BusinessOwner), nameof(UserRole.Employee))
                    .RequireAssertion(context => HasPrivilegedAssurance(context, accessOptions))
                    .RequireAssertion(HasValidTenantScope));
        });

        return services;
    }

    private static bool HasValidTenantScope(AuthorizationHandlerContext context) =>
        Guid.TryParse(
            context.User.FindFirstValue("tenant_id"),
            out var tenantId) && tenantId != Guid.Empty;

    private static bool HasPrivilegedAssurance(AuthorizationHandlerContext context, BusinessOwnerAccessOptions options) =>
        !options.RequiresAssurance(context.User.IsInRole(nameof(UserRole.BusinessOwner)),
            context.User.IsInRole(nameof(UserRole.SuperAdmin))) ||
        (context.User.HasClaim("email_verified", "true") && context.User.HasClaim("amr", "mfa"));
}
