using Ayarla.Application.DTOs.Chat;
using Ayarla.Application.DTOs.Common;
using Ayarla.Application.Models.Chat;

namespace Ayarla.Application.Interfaces.Services;

public interface IChatManager
{
    Task<ConversationDto> StartConversationAsync(Guid customerId, Guid businessId);
    Task<IReadOnlyList<ConversationDto>> GetConversationsAsync(ChatActor actor);
    Task<CursorPageDto<ConversationDto>> GetConversationsPageAsync(ChatActor actor,
        CursorPageRequestDto request, CancellationToken cancellationToken = default);
    Task EnsureConversationAccessAsync(ChatActor actor, Guid conversationId);
    Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(
        ChatActor actor,
        Guid conversationId,
        DateTimeOffset? beforeUtc,
        int pageSize);
    Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(
        ChatActor actor,
        Guid conversationId,
        DateTimeOffset? beforeUtc,
        int pageSize,
        Guid? beforeMessageId) => GetMessagesAsync(actor, conversationId, beforeUtc, pageSize);
    Task<ChatMessageDto> SendMessageAsync(
        ChatActor actor,
        Guid conversationId,
        Guid clientMessageId,
        string body);
}
