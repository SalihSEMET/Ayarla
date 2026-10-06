using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public sealed class ChatMessage : BaseEntity, ITenantOwned
{
    public bool IsModerationHidden { get; set; }
    public const int MaximumBodyLength = 2000;

    private ChatMessage()
    {
    }

    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid ConversationId { get; private set; }
    public Conversation Conversation { get; private set; } = null!;
    public Guid SenderId { get; private set; }
    public AppUser Sender { get; private set; } = null!;
    public Guid ClientMessageId { get; private set; }
    public string Body { get; private set; } = string.Empty;
    public DateTime SentAtUtc { get; private set; }

    public static ChatMessage Create(
        Guid tenantId,
        Guid conversationId,
        Guid senderId,
        Guid clientMessageId,
        string body,
        DateTime sentAtUtc)
    {
        if (tenantId == Guid.Empty || conversationId == Guid.Empty ||
            senderId == Guid.Empty || clientMessageId == Guid.Empty)
        {
            throw new ArgumentException("Message identifiers are required.");
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            throw new ArgumentException("Message body is required.", nameof(body));
        }

        var normalizedBody = body.Trim();
        if (normalizedBody.Length > MaximumBodyLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(body),
                $"Message body cannot exceed {MaximumBodyLength} characters.");
        }

        if (sentAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Message timestamps must use UTC.", nameof(sentAtUtc));
        }

        return new ChatMessage
        {
            TenantId = tenantId,
            ConversationId = conversationId,
            SenderId = senderId,
            ClientMessageId = clientMessageId,
            Body = normalizedBody,
            SentAtUtc = sentAtUtc
        };
    }
}
