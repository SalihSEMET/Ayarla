namespace Ayarla.Application.DTOs.Chat;

public sealed class ChatMessageDto
{
    public Guid MessageId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid ClientMessageId { get; set; }
    public Guid SenderId { get; set; }
    public string SenderName { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset SentAtUtc { get; set; }
    public bool IsReplay { get; set; }
}
