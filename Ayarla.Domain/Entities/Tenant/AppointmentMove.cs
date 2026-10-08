using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Tenant;

public sealed class AppointmentMove : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid AppointmentId { get; set; }
    public Guid RequestId { get; set; }
    public Guid ActorUserId { get; set; }
    public bool ByCustomer { get; set; }
    public DateTime PreviousStartAtUtc { get; set; }
    public DateTime NewStartAtUtc { get; set; }
    public string Reason { get; set; } = string.Empty;
}
