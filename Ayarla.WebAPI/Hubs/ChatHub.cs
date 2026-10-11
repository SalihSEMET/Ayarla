using Ayarla.Application.DTOs.Chat;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Authentication;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Realtime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Ayarla.WebAPI.Hubs;

[Authorize]
public sealed class ChatHub : Hub
{
    public const string MessageReceivedEvent = "MessageReceived";
    public const string MessageAcknowledgedEvent = "MessageAcknowledged";

    private readonly IChatManager _chatManager;
    private readonly BusinessOwnerAccessOptions _businessOwnerAccessOptions;

    public ChatHub(IChatManager chatManager, BusinessOwnerAccessOptions? businessOwnerAccessOptions = null)
    {
        _chatManager = chatManager;
        _businessOwnerAccessOptions = businessOwnerAccessOptions ?? new BusinessOwnerAccessOptions();
    }

    public async Task JoinConversation(Guid conversationId)
    {
        var actor = (Context.User ?? throw new HubException("Authentication is required."))
            .ToChatActor(_businessOwnerAccessOptions);
        await _chatManager.EnsureConversationAccessAsync(actor, conversationId);
        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            ChatGroups.ForConversation(conversationId, Context.User?.FindFirst(Ayarla.Infrastructure.Demo.DemoSchema.Claim)?.Value),
            Context.ConnectionAborted);
    }

    public Task LeaveConversation(Guid conversationId) =>
        Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            ChatGroups.ForConversation(conversationId, Context.User?.FindFirst(Ayarla.Infrastructure.Demo.DemoSchema.Claim)?.Value),
            Context.ConnectionAborted);

    public async Task SendMessage(Guid conversationId, SendChatMessageDto request)
    {
        var actor = (Context.User ?? throw new HubException("Authentication is required."))
            .ToChatActor(_businessOwnerAccessOptions);
        var message = await _chatManager.SendMessageAsync(
            actor,
            conversationId,
            request.ClientMessageId,
            request.Body);
        if (message.IsReplay)
        {
            await Clients.Caller.SendAsync(
                MessageAcknowledgedEvent,
                message,
                Context.ConnectionAborted);
            return;
        }

        await Clients.Group(ChatGroups.ForConversation(conversationId, Context.User?.FindFirst(Ayarla.Infrastructure.Demo.DemoSchema.Claim)?.Value)).SendAsync(
            "ConversationChanged",
            new { conversationId },
            Context.ConnectionAborted);
        // Group membership can outlive a suspension or role revocation. Broadcast no content;
        // recipients must fetch through the current database-backed access guard.
        await Clients.Caller.SendAsync(MessageAcknowledgedEvent, message, Context.ConnectionAborted);
    }
}
