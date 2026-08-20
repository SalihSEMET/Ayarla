using Ayarla.Domain.Enums;
using Hangfire.Dashboard;

namespace Ayarla.WebAPI.BackgroundJobs;

public sealed class PlatformAdminDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var user = context.GetHttpContext().User;
        return user.Identity?.IsAuthenticated == true &&
               user.IsInRole(nameof(UserRole.SuperAdmin));
    }
}
