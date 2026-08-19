namespace Ayarla.Domain.Common;

public interface ITenantOwned
{
    Guid TenantId { get; }
}
