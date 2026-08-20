using System.ComponentModel.DataAnnotations;
using Ayarla.Domain.Entities.Tenant;

namespace Ayarla.Application.DTOs.Chat;

public sealed class SendChatMessageDto
{
    public Guid ClientMessageId { get; set; }

    [Required]
    [StringLength(ChatMessage.MaximumBodyLength, MinimumLength = 1)]
    public string Body { get; set; } = string.Empty;
}
