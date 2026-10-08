using Ayarla.Application.DTOs.Chat;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Authentication;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize]
[ApiController]
[Route("api/chat")]
public sealed class ChatController : ControllerBase
{
    private readonly IChatManager _chatManager;
    private readonly BusinessOwnerAccessOptions _businessOwnerAccessOptions;

    public ChatController(IChatManager chatManager, BusinessOwnerAccessOptions? businessOwnerAccessOptions = null)
    {
        _chatManager = chatManager;
        _businessOwnerAccessOptions = businessOwnerAccessOptions ?? new BusinessOwnerAccessOptions();
    }

    [Authorize(Policy = AuthorizationPolicies.Customer)]
    [HttpPost("conversations")]
    public async Task<ActionResult<ConversationDto>> StartConversation(
        [FromBody] CreateConversationDto request) =>
        Ok(await _chatManager.StartConversationAsync(
            User.GetRequiredUserId(),
            request.BusinessId));

    [HttpGet("conversations")]
    public async Task<ActionResult<IReadOnlyList<ConversationDto>>> GetConversations() =>
        Ok(await _chatManager.GetConversationsAsync(User.ToChatActor(_businessOwnerAccessOptions)));

    [HttpGet("conversations/page")]
    public async Task<IActionResult> GetConversationsPage(
        [FromQuery] Ayarla.Application.DTOs.Common.CursorPageRequestDto request, CancellationToken cancellationToken)
        => Ok(await _chatManager.GetConversationsPageAsync(User.ToChatActor(_businessOwnerAccessOptions), request, cancellationToken));

    [HttpGet("conversations/{conversationId:guid}/messages")]
    public async Task<ActionResult<IReadOnlyList<ChatMessageDto>>> GetMessages(
        Guid conversationId,
        [FromQuery] DateTimeOffset? beforeUtc,
        [FromQuery] int pageSize = 50,
        [FromQuery] Guid? beforeMessageId = null) =>
        Ok(await _chatManager.GetMessagesAsync(
            User.ToChatActor(_businessOwnerAccessOptions),
            conversationId,
            beforeUtc,
            pageSize,
            beforeMessageId));

    [HttpPost("conversations/{conversationId:guid}/messages")]
    public async Task<ActionResult<ChatMessageDto>> SendMessage(
        Guid conversationId,
        [FromBody] SendChatMessageDto request) =>
        Ok(await _chatManager.SendMessageAsync(
            User.ToChatActor(_businessOwnerAccessOptions),
            conversationId,
            request.ClientMessageId,
            request.Body));
}
