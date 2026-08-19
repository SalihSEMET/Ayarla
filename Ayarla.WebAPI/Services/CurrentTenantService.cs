using System.Security.Claims;
using Ayarla.Application.Interfaces;

namespace Ayarla.WebAPI.Services;

public class CurrentTenantService : ITenantService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentTenantService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? GetTenantId()
    {
        var tenantIdStr = _httpContextAccessor.HttpContext?.User?.FindFirstValue("tenant_id");
        if (Guid.TryParse(tenantIdStr, out var tenantId)) 
            return tenantId;
            
        return null;
    }
}
