using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WhatsAppAI.Application.Configuration;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.Data;

namespace WhatsAppAI.Infrastructure.Services;

public class ConversationSessionService : IConversationSessionService
{
    private readonly ApplicationDbContext _context;
    private readonly ConversationOptions _options;
    private readonly ILogger<ConversationSessionService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ConversationSessionService(
        ApplicationDbContext context,
        IOptions<ConversationOptions> options,
        ILogger<ConversationSessionService> logger)
    {
        _context = context;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<Conversation> GetOrCreateConversationAsync(
        string customerPhoneNumber,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _context.Conversations
            .FirstOrDefaultAsync(
                c => c.CustomerPhoneNumber == customerPhoneNumber && c.TenantId == tenantId,
                cancellationToken);

        if (conversation is not null)
        {
            return conversation;
        }

        var now = DateTime.UtcNow;
        conversation = new Conversation
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CustomerPhoneNumber = customerPhoneNumber,
            LastMessageAt = now,
            SessionContextSince = now,
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.Conversations.Add(conversation);
        await _context.SaveChangesAsync(cancellationToken);
        return conversation;
    }

    public Task<ConversationSessionState> GetSessionStateAsync(
        Conversation conversation,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(conversation.SessionState))
        {
            return Task.FromResult(new ConversationSessionState());
        }

        var state = JsonSerializer.Deserialize<ConversationSessionState>(conversation.SessionState, JsonOptions);
        return Task.FromResult(state ?? new ConversationSessionState());
    }

    public async Task SaveSessionStateAsync(
        Conversation conversation,
        ConversationSessionState state,
        CancellationToken cancellationToken = default)
    {
        conversation.SessionState = JsonSerializer.Serialize(state, JsonOptions);
        conversation.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task AddMessageAsync(
        Conversation conversation,
        string senderPhoneNumber,
        string content,
        bool isFromCustomer,
        MessageType messageType = MessageType.Text,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var message = new ConversationMessage
        {
            Id = Guid.NewGuid(),
            TenantId = conversation.TenantId,
            ConversationId = conversation.Id,
            SenderPhoneNumber = senderPhoneNumber,
            Content = content,
            IsFromCustomer = isFromCustomer,
            MessageType = messageType,
            CreatedAt = now,
            UpdatedAt = now
        };

        conversation.Messages.Add(message);
        conversation.LastMessageAt = now;
        conversation.UpdatedAt = now;

        _context.ConversationMessages.Add(message);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ConversationMessage>> GetRecentMessagesAsync(
        Guid conversationId,
        int limit = 30,
        CancellationToken cancellationToken = default)
    {
        return await _context.ConversationMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .OrderByDescending(m => m.CreatedAt)
            .Take(limit)
            .OrderBy(m => m.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> GetCustomerMessageCountAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        return await _context.ConversationMessages
            .AsNoTracking()
            .CountAsync(m => m.ConversationId == conversationId && m.IsFromCustomer, cancellationToken);
    }

    public async Task<int> GetCustomerMessageCountSinceContextAsync(
        Conversation conversation,
        CancellationToken cancellationToken = default)
    {
        var query = _context.ConversationMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversation.Id && m.IsFromCustomer);

        if (conversation.SessionContextSince.HasValue)
        {
            query = query.Where(m => m.CreatedAt >= conversation.SessionContextSince.Value);
        }

        return await query.CountAsync(cancellationToken);
    }

    public async Task ResetSessionAsync(
        Conversation conversation,
        CancellationToken cancellationToken = default)
    {
        await StartFreshSessionAsync(conversation, deleteAllMessages: true, cancellationToken);
    }

    public async Task StartFreshSessionAsync(
        Conversation conversation,
        bool deleteAllMessages = false,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        if (deleteAllMessages)
        {
            var deleted = await _context.ConversationMessages
                .Where(m => m.ConversationId == conversation.Id)
                .ExecuteDeleteAsync(cancellationToken);

            _logger.LogInformation(
                "Deleted all {Count} messages for {Phone} (full admin reset)",
                deleted,
                conversation.CustomerPhoneNumber);

            conversation.SessionContextSince = now;
        }
        else
        {
            var keepFrom = conversation.LastMessageAt;
            var deleted = await _context.ConversationMessages
                .Where(m => m.ConversationId == conversation.Id && m.CreatedAt < keepFrom)
                .ExecuteDeleteAsync(cancellationToken);

            _logger.LogInformation(
                "Deleted {Count} pre-session messages for {Phone}; context starts at {Since}",
                deleted,
                conversation.CustomerPhoneNumber,
                keepFrom);

            conversation.SessionContextSince = keepFrom;
        }

        conversation.SessionState = null;
        conversation.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Fresh session started for {Phone} — cart cleared, chat context reset",
            conversation.CustomerPhoneNumber);
    }

    public async Task StartFreshSessionByConversationIdAsync(
        Guid conversationId,
        bool deleteAllMessages = false,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _context.Conversations.FindAsync([conversationId], cancellationToken);
        if (conversation is null)
        {
            return;
        }

        await StartFreshSessionAsync(conversation, deleteAllMessages, cancellationToken);
    }

    public async Task<bool> TryResetExpiredSessionAsync(
        Conversation conversation,
        TimeSpan idleBeforeMessage,
        CancellationToken cancellationToken = default)
    {
        if (_options.SessionIdleExpiryHours <= 0)
        {
            return false;
        }

        if (idleBeforeMessage < TimeSpan.FromHours(_options.SessionIdleExpiryHours))
        {
            return false;
        }

        if (!HasPersistedSession(conversation))
        {
            return false;
        }

        _logger.LogInformation(
            "Session expired after {Hours:F1}h idle for {Phone}",
            idleBeforeMessage.TotalHours,
            conversation.CustomerPhoneNumber);

        await StartFreshSessionAsync(conversation, cancellationToken: cancellationToken);
        return true;
    }

    public async Task<bool> TryFreshStartOnGreetingAsync(
        Conversation conversation,
        ConversationSessionState session,
        string classifiedIntent,
        TimeSpan idleBeforeMessage,
        CancellationToken cancellationToken = default)
    {
        if (session.Cart.Count == 0 && session.LastSearchResults.Count == 0 && !session.Delivery.HasAnyField)
        {
            return false;
        }

        if (classifiedIntent is not "greeting" and not "help")
        {
            return false;
        }

        var greetingThreshold = TimeSpan.FromMinutes(Math.Max(0, _options.FreshStartOnGreetingAfterMinutes));

        if (idleBeforeMessage >= greetingThreshold)
        {
            await StartFreshSessionAsync(conversation, cancellationToken: cancellationToken);
            return true;
        }

        return false;
    }

    public async Task<bool> TryFreshStartForNewShoppingAsync(
        Conversation conversation,
        ConversationSessionState session,
        bool recommendFreshSession,
        CancellationToken cancellationToken = default)
    {
        if (session.Cart.Count == 0 || !recommendFreshSession)
        {
            return false;
        }

        _logger.LogInformation(
            "AI recommended fresh session with stale cart for {Phone}",
            conversation.CustomerPhoneNumber);

        await StartFreshSessionAsync(conversation, cancellationToken: cancellationToken);
        return true;
    }

    private static bool HasPersistedSession(Conversation conversation) =>
        !string.IsNullOrWhiteSpace(conversation.SessionState);

    public async Task<ClearAllTestingMessagesResult> ClearAllMessagesForTestingAsync(
        CancellationToken cancellationToken = default)
    {
        if (!_options.EnableTestingDataReset)
        {
            throw new InvalidOperationException("Testing data reset is disabled in configuration.");
        }

        var messagesDeleted = await _context.ConversationMessages.ExecuteDeleteAsync(cancellationToken);
        var queuedDeleted = await _context.QueuedWhatsAppMessages.ExecuteDeleteAsync(cancellationToken);
        var processedDeleted = await _context.ProcessedWhatsAppMessages.ExecuteDeleteAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var conversations = await _context.Conversations.ToListAsync(cancellationToken);
        foreach (var conversation in conversations)
        {
            conversation.SessionState = null;
            conversation.SessionContextSince = now;
            conversation.UpdatedAt = now;
        }

        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogWarning(
            "Testing reset: deleted {Messages} messages, reset {Conversations} conversations, cleared {Queued} queue jobs and {Processed} webhook dedup entries",
            messagesDeleted,
            conversations.Count,
            queuedDeleted,
            processedDeleted);

        return new ClearAllTestingMessagesResult
        {
            MessagesDeleted = messagesDeleted,
            ConversationsReset = conversations.Count,
            QueuedMessagesDeleted = queuedDeleted,
            ProcessedWebhookEntriesDeleted = processedDeleted
        };
    }
}
