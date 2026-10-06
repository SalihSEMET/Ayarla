using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

public sealed class ConsumedLocationProof : BaseEntity
{
    public Guid ApplicationId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid BusinessId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public Guid Nonce { get; set; }
}
