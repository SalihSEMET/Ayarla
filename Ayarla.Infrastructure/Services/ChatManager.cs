using System.Data;
using Ayarla.Application.DTOs.Chat;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.Chat;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class ChatManager : IChatManager
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public ChatManager(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task<ConversationDto> StartConversationAsync(Guid customerId, Guid businessId)
    {
        if (customerId == Guid.Empty || businessId == Guid.Empty)
        {
            throw new ArgumentException("Customer and business identifiers are required.");
        }

        await EnsureActiveCustomerAsync(customerId);
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable);
        var business = await _context.Businesses
            .AsNoTracking()
            .Where(item => item.Id == businessId)
            .Select(item => new { item.Id, item.TenantId, item.Name })
            .SingleOrDefaultAsync()
            ?? throw new KeyNotFoundException("Business not found.");
        var existing = await _context.Conversations
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(conversation =>
                conversation.TenantId == business.TenantId &&
                conversation.CustomerId == customerId &&
                conversation.IsActive);
        if (existing is null)
        {
            existing = Conversation.Create(business.TenantId, customerId);
            _context.Conversations.Add(existing);
            await _context.SaveChangesAsync();
        }

        var customerName = await _context.Users
            .Where(user => user.Id == customerId)
            .Select(user => user.FirstName + " " + user.LastName)
            .SingleAsync();
        await transaction.CommitAsync();
        return new ConversationDto
        {
            ConversationId = existing.Id,
            BusinessId = business.Id,
            BusinessName = business.Name,
            CustomerId = customerId,
            CustomerName = customerName,
            LastMessageAtUtc = existing.LastMessageAtUtc.HasValue
                ? new DateTimeOffset(existing.LastMessageAtUtc.Value)
                : null
        };
    }

    public async Task<IReadOnlyList<ConversationDto>> GetConversationsAsync(ChatActor actor)
    {
        var scope = await ResolveActorScopeAsync(actor);
        var query = _context.Conversations
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(conversation => conversation.IsActive);
        query = scope.TenantId.HasValue
            ? query.Where(conversation => conversation.TenantId == scope.TenantId.Value)
            : query.Where(conversation => conversation.CustomerId == actor.UserId);

        var conversations = await query
            .Join(
                _context.Businesses,
                conversation => conversation.TenantId,
                business => business.TenantId,
                (conversation, business) => new
                {
                    ConversationId = conversation.Id,
                    BusinessId = business.Id,
                    BusinessName = business.Name,
                    conversation.CustomerId,
                    CustomerName = conversation.Customer.FirstName + " " + conversation.Customer.LastName,
                    conversation.LastMessageAtUtc
                })
            .OrderByDescending(item => item.LastMessageAtUtc)
            .ThenBy(item => item.ConversationId)
            .ToListAsync();
        return conversations
            .Select(item => new ConversationDto
            {
                ConversationId = item.ConversationId,
                BusinessId = item.BusinessId,
                BusinessName = item.BusinessName,
                CustomerId = item.CustomerId,
                CustomerName = item.CustomerName,
                LastMessageAtUtc = item.LastMessageAtUtc.HasValue
                    ? new DateTimeOffset(item.LastMessageAtUtc.Value)
                    : null
            })
            .ToList();
    }

    public async Task EnsureConversationAccessAsync(ChatActor actor, Guid conversationId)
    {
        _ = await GetConversationAccessAsync(actor, conversationId);
    }

    public async Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(
        ChatActor actor,
        Guid conversationId,
        DateTimeOffset? beforeUtc,
        int pageSize)
    {
        if (pageSize is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be between 1 and 100.");
        }

        var access = await GetConversationAccessAsync(actor, conversationId);
        var query = _context.ChatMessages
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(message =>
                message.TenantId == access.TenantId &&
                message.ConversationId == conversationId &&
                message.IsActive);
        if (beforeUtc.HasValue)
        {
            var boundaryUtc = beforeUtc.Value.UtcDateTime;
            query = query.Where(message => message.SentAtUtc < boundaryUtc);
        }

        var messages = await query
            .OrderByDescending(message => message.SentAtUtc)
            .ThenByDescending(message => message.Id)
            .Take(pageSize)
            .Select(message => new
            {
                MessageId = message.Id,
                message.ConversationId,
                message.ClientMessageId,
                message.SenderId,
                SenderName = message.Sender.FirstName + " " + message.Sender.LastName,
                message.Body,
                message.SentAtUtc
            })
            .ToListAsync();
        return messages
            .Select(message => new ChatMessageDto
            {
                MessageId = message.MessageId,
                ConversationId = message.ConversationId,
                ClientMessageId = message.ClientMessageId,
                SenderId = message.SenderId,
                SenderName = message.SenderName,
                Body = message.Body,
                SentAtUtc = new DateTimeOffset(message.SentAtUtc)
            })
            .Reverse()
            .ToList();
    }

    public async Task<ChatMessageDto> SendMessageAsync(
        ChatActor actor,
        Guid conversationId,
        Guid clientMessageId,
        string body)
    {
        if (clientMessageId == Guid.Empty)
        {
            throw new ArgumentException("Client message ID is required.", nameof(clientMessageId));
        }

        var access = await GetConversationAccessAsync(actor, conversationId);
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var sentAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var lockedConversations = await _context.Conversations
            .IgnoreQueryFilters()
            .Where(conversation =>
                conversation.TenantId == access.TenantId &&
                conversation.Id == conversationId &&
                conversation.IsActive)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                conversation => conversation.UpdatedAt,
                sentAtUtc));
        if (lockedConversations != 1)
        {
            throw new KeyNotFoundException("Conversation not found.");
        }

        var existing = await _context.ChatMessages
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(message =>
                message.TenantId == access.TenantId &&
                message.ConversationId == conversationId &&
                message.ClientMessageId == clientMessageId)
            .Select(message => new
            {
                MessageId = message.Id,
                message.ConversationId,
                message.ClientMessageId,
                message.SenderId,
                SenderName = message.Sender.FirstName + " " + message.Sender.LastName,
                message.Body,
                message.SentAtUtc
            })
            .SingleOrDefaultAsync();
        if (existing is not null)
        {
            await transaction.CommitAsync();
            return new ChatMessageDto
            {
                MessageId = existing.MessageId,
                ConversationId = existing.ConversationId,
                ClientMessageId = existing.ClientMessageId,
                SenderId = existing.SenderId,
                SenderName = existing.SenderName,
                Body = existing.Body,
                SentAtUtc = new DateTimeOffset(existing.SentAtUtc),
                IsReplay = true
            };
        }

        var conversation = await _context.Conversations
            .IgnoreQueryFilters()
            .SingleAsync(item =>
                item.TenantId == access.TenantId &&
                item.Id == conversationId);
        var message = ChatMessage.Create(
            access.TenantId,
            conversationId,
            actor.UserId,
            clientMessageId,
            body,
            sentAtUtc);
        conversation.RecordMessage(sentAtUtc);
        _context.ChatMessages.Add(message);
        await _context.SaveChangesAsync();
        var senderName = await _context.Users
            .Where(user => user.Id == actor.UserId)
            .Select(user => user.FirstName + " " + user.LastName)
            .SingleAsync();
        await transaction.CommitAsync();

        return new ChatMessageDto
        {
            MessageId = message.Id,
            ConversationId = conversationId,
            ClientMessageId = clientMessageId,
            SenderId = actor.UserId,
            SenderName = senderName,
            Body = message.Body,
            SentAtUtc = new DateTimeOffset(sentAtUtc)
        };
    }

    private async Task<ConversationAccess> GetConversationAccessAsync(
        ChatActor actor,
        Guid conversationId)
    {
        if (conversationId == Guid.Empty)
        {
            throw new ArgumentException("Conversation ID is required.", nameof(conversationId));
        }

        var conversation = await _context.Conversations
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.Id == conversationId && item.IsActive)
            .Select(item => new ConversationAccess(item.TenantId, item.CustomerId))
            .SingleOrDefaultAsync()
            ?? throw new KeyNotFoundException("Conversation not found.");
        var scope = await ResolveActorScopeAsync(actor);
        var canAccessAsBusiness = scope.TenantId == conversation.TenantId;
        var canAccessAsCustomer = scope.IsCustomer && conversation.CustomerId == actor.UserId;
        if (!canAccessAsBusiness && !canAccessAsCustomer)
        {
            throw new UnauthorizedAccessException("Conversation access was denied.");
        }

        return conversation;
    }

    private async Task<ActorScope> ResolveActorScopeAsync(ChatActor actor)
    {
        if (actor.UserId == Guid.Empty || !await _context.Users.AnyAsync(user => user.Id == actor.UserId))
        {
            throw new UnauthorizedAccessException("An active user is required.");
        }

        var claimsBusinessRole = actor.TenantId.HasValue && actor.Roles.Any(role =>
            role is UserRole.BusinessOwner or UserRole.Employee);
        if (claimsBusinessRole)
        {
            var hasMembership = await _context.UserRoleAssignments.AnyAsync(assignment =>
                assignment.UserId == actor.UserId &&
                assignment.TenantId == actor.TenantId &&
                (assignment.Role == UserRole.BusinessOwner || assignment.Role == UserRole.Employee));
            if (hasMembership)
            {
                return new ActorScope(actor.TenantId, IsCustomer: false);
            }
        }

        var claimsCustomerRole = actor.Roles.Contains(UserRole.Customer);
        if (claimsCustomerRole && await IsActiveCustomerAsync(actor.UserId))
        {
            return new ActorScope(TenantId: null, IsCustomer: true);
        }

        throw new UnauthorizedAccessException("An active chat membership is required.");
    }

    private async Task EnsureActiveCustomerAsync(Guid customerId)
    {
        if (!await _context.Users.AnyAsync(user => user.Id == customerId) ||
            !await IsActiveCustomerAsync(customerId))
        {
            throw new UnauthorizedAccessException("An active customer membership is required.");
        }
    }

    private Task<bool> IsActiveCustomerAsync(Guid customerId) =>
        _context.UserRoleAssignments.AnyAsync(assignment =>
            assignment.UserId == customerId &&
            assignment.TenantId == null &&
            assignment.Role == UserRole.Customer);

    private sealed record ConversationAccess(Guid TenantId, Guid CustomerId);
    private sealed record ActorScope(Guid? TenantId, bool IsCustomer);
}
