using System.Data;
using Ayarla.Application.DTOs.Chat;
using Ayarla.Application.DTOs.Common;
using Ayarla.Application.Exceptions;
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
        if (customerId == Guid.Empty)
        {
            throw new AuthenticationFailedException("An active user is required.");
        }

        if (businessId == Guid.Empty)
        {
            throw new RequestValidationException("Business ID is required.");
        }

        await EnsureActiveCustomerAsync(customerId);
        var reference = await _context.Businesses.AsNoTracking().Where(x => x.Id == businessId && x.VerificationStatus == BusinessVerificationStatus.Verified)
            .Select(x => new { x.OwnerId }).SingleOrDefaultAsync() ?? throw new ResourceNotFoundException("Business not found.");
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable);
        await TrustOperationGuard.LockUsersAsync(_context, customerId, reference.OwnerId);
        await BusinessBookingLock.AcquireByIdAsync(_context, businessId);
        await EnsureActiveCustomerAsync(customerId);
        await TrustOperationGuard.EnsureNotBlockedAsync(_context, customerId, reference.OwnerId);
        var business = await _context.Businesses
            .AsNoTracking()
            .Where(item => item.Id == businessId && item.VerificationStatus == BusinessVerificationStatus.Verified && item.Owner.IsActive && !item.Owner.IsTrustSuspended)
            .Select(item => new { item.Id, item.TenantId, item.Name, item.TimeZoneId })
            .SingleOrDefaultAsync()
            ?? throw new ResourceNotFoundException("Business not found.");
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
            .SingleOrDefaultAsync()
            ?? throw new AuthenticationFailedException("An active user is required.");
        await transaction.CommitAsync();
        return new ConversationDto
        {
            ConversationId = existing.Id,
            BusinessId = business.Id,
            BusinessName = business.Name,
            CustomerId = customerId,
            CustomerName = customerName,
            TimeZoneId = business.TimeZoneId,
            LastMessageAtUtc = existing.LastMessageAtUtc.HasValue
                ? new DateTimeOffset(existing.LastMessageAtUtc.Value)
                : null
        };
    }

    public async Task<IReadOnlyList<ConversationDto>> GetConversationsAsync(ChatActor actor)
        => (await GetConversationsCoreAsync(actor, null, CancellationToken.None)).Items;

    public Task<CursorPageDto<ConversationDto>> GetConversationsPageAsync(ChatActor actor,
        CursorPageRequestDto request, CancellationToken cancellationToken = default)
        => GetConversationsCoreAsync(actor, request, cancellationToken);

    private async Task<CursorPageDto<ConversationDto>> GetConversationsCoreAsync(ChatActor actor,
        CursorPageRequestDto? request, CancellationToken cancellationToken)
    {
        var scope = await ResolveActorScopeAsync(actor);
        var cursorScope = $"conversations:{actor.UserId}:{scope.TenantId}";
        var cursor = request is null ? null : KeysetPagination.Decode(request, cursorScope);
        var query = _context.Conversations
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(conversation => conversation.IsActive);
        query = scope.TenantId.HasValue
            ? query.Where(conversation => conversation.TenantId == scope.TenantId.Value)
            : query.Where(conversation => conversation.CustomerId == actor.UserId);
        // Null-last legacy ordering is retained; empty conversations sort at MinValue.
        if (request is not null)
            query = KeysetPagination.Seek(query, cursor, c => c.LastMessageAtUtc ?? DateTime.MinValue);

        var ordered = query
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
                    conversation.LastMessageAtUtc,
                    business.TimeZoneId,
                    LastMessagePreview = _context.ChatMessages.IgnoreQueryFilters()
                        .Where(message => message.IsActive && !message.IsModerationHidden &&
                            message.TenantId == conversation.TenantId &&
                            message.ConversationId == conversation.Id)
                        .OrderByDescending(message => message.SentAtUtc)
                        .ThenByDescending(message => message.Id)
                        .Select(message => message.Body.Length > 160 ? message.Body.Substring(0, 160) : message.Body)
                        .FirstOrDefault(),
                    UnreadCount = _context.UserNotifications
                        .Count(notification => notification.IsActive &&
                            notification.RecipientUserId == actor.UserId &&
                            notification.TenantId == conversation.TenantId &&
                            notification.ConversationId == conversation.Id &&
                            notification.ReadAtUtc == null)
                })
            .OrderByDescending(item => item.LastMessageAtUtc);
        ordered = request is null ? ordered.ThenBy(item => item.ConversationId) : ordered.ThenByDescending(item => item.ConversationId);
        var conversations = await (request is null ? ordered : ordered.Take(request.PageSize + 1))
            .ToListAsync(cancellationToken);
        var rows = conversations
            .Select(item => new ConversationDto
            {
                ConversationId = item.ConversationId,
                BusinessId = item.BusinessId,
                BusinessName = item.BusinessName,
                CustomerId = item.CustomerId,
                CustomerName = item.CustomerName,
                TimeZoneId = item.TimeZoneId,
                LastMessagePreview = item.LastMessagePreview,
                UnreadCount = item.UnreadCount,
                LastMessageAtUtc = item.LastMessageAtUtc.HasValue
                    ? new DateTimeOffset(item.LastMessageAtUtc.Value)
                    : null
            })
            .ToList();
        return request is null ? new(rows, null) : KeysetPagination.Page(rows, request, cursorScope,
            c => c.LastMessageAtUtc?.UtcDateTime ?? DateTime.MinValue, c => c.ConversationId);
    }

    public async Task EnsureConversationAccessAsync(ChatActor actor, Guid conversationId)
    {
        _ = await GetConversationAccessAsync(actor, conversationId);
    }

    public Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(
        ChatActor actor,
        Guid conversationId,
        DateTimeOffset? beforeUtc,
        int pageSize) => GetMessagesAsync(actor, conversationId, beforeUtc, pageSize, null);

    public async Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(
        ChatActor actor,
        Guid conversationId,
        DateTimeOffset? beforeUtc,
        int pageSize,
        Guid? beforeMessageId)
    {
        if (pageSize is < 1 or > 100)
        {
            throw new RequestValidationException("Page size must be between 1 and 100.");
        }
        if (beforeMessageId.HasValue && (!beforeUtc.HasValue || beforeMessageId == Guid.Empty))
        {
            throw new RequestValidationException("A timestamp and non-empty message ID are required for the cursor.");
        }

        var access = await GetConversationAccessAsync(actor, conversationId);
        var query = _context.ChatMessages
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(message =>
                message.TenantId == access.TenantId &&
                message.ConversationId == conversationId &&
                message.IsActive && !message.IsModerationHidden);
        if (beforeUtc.HasValue)
        {
            var boundaryUtc = beforeUtc.Value.UtcDateTime;
            query = beforeMessageId.HasValue
                ? query.Where(message => message.SentAtUtc < boundaryUtc ||
                    (message.SentAtUtc == boundaryUtc && message.Id.CompareTo(beforeMessageId.Value) < 0))
                : query.Where(message => message.SentAtUtc < boundaryUtc);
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
            throw new RequestValidationException("Client message ID is required.");
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            throw new RequestValidationException("Message body is required.");
        }

        if (body.Trim().Length > ChatMessage.MaximumBodyLength)
        {
            throw new RequestValidationException(
                $"Message body cannot exceed {ChatMessage.MaximumBodyLength} characters.");
        }

        var access = await GetConversationAccessAsync(actor, conversationId);
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var businessReference = await _context.Businesses.AsNoTracking().Where(x => x.TenantId == access.TenantId)
            .Select(x => new { x.Id, x.OwnerId }).SingleAsync();
        await TrustOperationGuard.LockUsersAsync(_context, actor.UserId, access.CustomerId, businessReference.OwnerId);
        await BusinessBookingLock.AcquireByIdAsync(_context, businessReference.Id);
        _ = await GetConversationAccessAsync(actor, conversationId);
        if (!await _context.Businesses.AnyAsync(x => x.Id == businessReference.Id && x.VerificationStatus == BusinessVerificationStatus.Verified && x.Owner.IsActive && !x.Owner.IsTrustSuspended))
            throw new ForbiddenException("İşletme yeni mesajlaşmaya açık değil.");
        await TrustOperationGuard.EnsureNotBlockedAsync(_context, actor.UserId, access.CustomerId);
        await TrustOperationGuard.EnsureNotBlockedAsync(_context, businessReference.OwnerId, access.CustomerId);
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
            throw new ResourceNotFoundException("Conversation not found.");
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
                Body = message.IsModerationHidden ? "[Moderasyon nedeniyle kaldırıldı]" : message.Body,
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
            .SingleOrDefaultAsync(item =>
                item.TenantId == access.TenantId &&
                item.Id == conversationId)
            ?? throw new ResourceNotFoundException("Conversation not found.");
        var message = ChatMessage.Create(
            access.TenantId,
            conversationId,
            actor.UserId,
            clientMessageId,
            body,
            sentAtUtc);
        try
        {
            conversation.RecordMessage(sentAtUtc);
        }
        catch (InvalidOperationException exception)
        {
            throw new ConflictException(exception.Message, exception);
        }
        _context.ChatMessages.Add(message);
        await _context.SaveChangesAsync();
        var senderName = await _context.Users
            .Where(user => user.Id == actor.UserId)
            .Select(user => user.FirstName + " " + user.LastName)
            .SingleOrDefaultAsync()
            ?? throw new AuthenticationFailedException("An active user is required.");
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
            throw new RequestValidationException("Conversation ID is required.");
        }

        var conversation = await _context.Conversations
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.Id == conversationId && item.IsActive)
            .Select(item => new ConversationAccess(item.TenantId, item.CustomerId))
            .SingleOrDefaultAsync()
            ?? throw new ResourceNotFoundException("Conversation not found.");
        var scope = await ResolveActorScopeAsync(actor);
        var canAccessAsBusiness = scope.TenantId == conversation.TenantId;
        var canAccessAsCustomer = scope.IsCustomer && conversation.CustomerId == actor.UserId;
        if (!canAccessAsBusiness && !canAccessAsCustomer)
        {
            throw new ForbiddenException("Conversation access was denied.");
        }

        return conversation;
    }

    private async Task<ActorScope> ResolveActorScopeAsync(ChatActor actor)
    {
        if (actor.UserId == Guid.Empty || !await _context.Users.AnyAsync(user => user.Id == actor.UserId && !user.IsTrustSuspended))
        {
            throw new AuthenticationFailedException("An active user is required.");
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

        throw new ForbiddenException("An active chat membership is required.");
    }

    private async Task EnsureActiveCustomerAsync(Guid customerId)
    {
        if (!await _context.Users.AnyAsync(user => user.Id == customerId && !user.IsTrustSuspended))
        {
            throw new AuthenticationFailedException("An active user is required.");
        }

        if (!await IsActiveCustomerAsync(customerId))
        {
            throw new ForbiddenException("An active customer membership is required.");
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
