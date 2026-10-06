using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

public sealed class UserBlock : BaseEntity
{
    public Guid BlockerId { get; set; }
    public Guid BlockedId { get; set; }
    public string Reason { get; set; } = string.Empty;
}
