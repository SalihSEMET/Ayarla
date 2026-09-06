using System.Security.Claims;
using Ayarla.Domain.Enums;
using Microsoft.AspNetCore.Authorization;

namespace Ayarla.WebAPI.Authorization;

public static class AuthorizationServiceCollectionExtensions
{
    public static IServiceCollection AddAyarlaAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();

            options.AddPolicy(AuthorizationPolicies.PlatformAdmin, policy =>
                policy.RequireRole(nameof(UserRole.SuperAdmin)));
            options.AddPolicy(AuthorizationPolicies.BusinessOwner, policy =>
                policy.RequireRole(nameof(UserRole.BusinessOwner))
                    .RequireAssertion(HasValidTenantScope));
            options.AddPolicy(AuthorizationPolicies.Employee, policy =>
                policy.RequireRole(nameof(UserRole.Employee))
                    .RequireAssertion(HasValidTenantScope));
            options.AddPolicy(AuthorizationPolicies.Customer, policy =>
                policy.RequireRole(nameof(UserRole.Customer)));
            options.AddPolicy(AuthorizationPolicies.QueueStaff, policy =>
                policy.RequireRole(nameof(UserRole.BusinessOwner), nameof(UserRole.Employee))
                    .RequireAssertion(HasValidTenantScope));
            options.AddPolicy(AuthorizationPolicies.AppointmentStaff, policy =>
                policy.RequireRole(nameof(UserRole.BusinessOwner), nameof(UserRole.Employee))
                    .RequireAssertion(HasValidTenantScope));
        });

        return services;
    }

    private static bool HasValidTenantScope(AuthorizationHandlerContext context) =>
        Guid.TryParse(
            context.User.FindFirstValue("tenant_id"),
            out var tenantId) && tenantId != Guid.Empty;
}
