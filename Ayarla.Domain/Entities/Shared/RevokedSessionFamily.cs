using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

// A durable tombstone prevents a racing refresh from resurrecting a signed-out device.
public sealed class RevokedSessionFamily : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid FamilyId { get; set; }
}
