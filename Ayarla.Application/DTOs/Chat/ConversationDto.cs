namespace Ayarla.Application.DTOs.Chat;

public sealed class ConversationDto
{
    public Guid ConversationId { get; set; }
    public Guid BusinessId { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public DateTimeOffset? LastMessageAtUtc { get; set; }
    public string? LastMessagePreview { get; set; }
    public int UnreadCount { get; set; }
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
}
