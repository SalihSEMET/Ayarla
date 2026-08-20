using Ayarla.Domain.Entities.Tenant;

namespace Ayarla.Domain.Tests.Operations;

public sealed class ChatPolicyTests
{
    [Fact]
    public void Message_is_normalized_and_advances_conversation_activity()
    {
        var tenantId = Guid.CreateVersion7();
        var conversation = Conversation.Create(tenantId, Guid.CreateVersion7());
        var sentAtUtc = new DateTime(2030, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var message = ChatMessage.Create(
            tenantId,
            conversation.Id,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "  Hello Ayarla  ",
            sentAtUtc);

        conversation.RecordMessage(sentAtUtc);

        Assert.Equal("Hello Ayarla", message.Body);
        Assert.Equal(sentAtUtc, conversation.LastMessageAtUtc);
    }

    [Fact]
    public void Message_rejects_empty_oversized_and_non_utc_content()
    {
        var tenantId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        var senderId = Guid.CreateVersion7();
        var clientMessageId = Guid.CreateVersion7();
        var sentAtUtc = new DateTime(2030, 1, 1, 8, 0, 0, DateTimeKind.Utc);

        Assert.Throws<ArgumentException>(() => ChatMessage.Create(
            tenantId,
            conversationId,
            senderId,
            clientMessageId,
            " ",
            sentAtUtc));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChatMessage.Create(
            tenantId,
            conversationId,
            senderId,
            clientMessageId,
            new string('x', ChatMessage.MaximumBodyLength + 1),
            sentAtUtc));
        Assert.Throws<ArgumentException>(() => ChatMessage.Create(
            tenantId,
            conversationId,
            senderId,
            clientMessageId,
            "Hello",
            DateTime.SpecifyKind(sentAtUtc, DateTimeKind.Local)));
    }
}
