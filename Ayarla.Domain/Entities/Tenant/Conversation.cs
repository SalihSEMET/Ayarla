using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public sealed class Conversation : BaseEntity, ITenantOwned
{
    private Conversation()
    {
    }

    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid CustomerId { get; private set; }
    public AppUser Customer { get; private set; } = null!;
    public DateTime? LastMessageAtUtc { get; private set; }
    public ICollection<ChatMessage> Messages { get; private set; } = new List<ChatMessage>();

    public static Conversation Create(Guid tenantId, Guid customerId)
    {
        if (tenantId == Guid.Empty || customerId == Guid.Empty)
        {
            throw new ArgumentException("Conversation identifiers are required.");
        }

        return new Conversation
        {
            TenantId = tenantId,
            CustomerId = customerId
        };
    }

    public void RecordMessage(DateTime sentAtUtc)
    {
        if (sentAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Message timestamps must use UTC.", nameof(sentAtUtc));
        }

        if (LastMessageAtUtc.HasValue && sentAtUtc < LastMessageAtUtc.Value)
        {
            throw new InvalidOperationException("A message cannot precede the current conversation activity.");
        }

        LastMessageAtUtc = sentAtUtc;
        UpdatedAt = sentAtUtc;
    }
}
