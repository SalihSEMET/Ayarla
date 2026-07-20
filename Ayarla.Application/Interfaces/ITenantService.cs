namespace Ayarla.Application.Interfaces;
public interface ITenantService
{
    string? GetTenantSchema();

    Guid? GetTenantId();
}