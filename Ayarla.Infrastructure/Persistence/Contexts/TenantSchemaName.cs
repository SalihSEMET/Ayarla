namespace Ayarla.Infrastructure.Persistence.Contexts;

public static class TenantSchemaName
{
    public static string FromTenantId(Guid tenantId) => $"tenant_{tenantId:N}";
}
