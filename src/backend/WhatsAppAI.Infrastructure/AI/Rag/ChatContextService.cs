using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WhatsAppAI.Application.Configuration;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Application.Models;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Infrastructure.Data;

namespace WhatsAppAI.Infrastructure.AI.Rag;

/// <summary>
/// Loads the full current-session transcript for SK ChatHistory and RAG/intent prompts.
/// Messages before the last reset are deleted from the DB (see ConversationSessionService).
/// </summary>
public class ChatContextService : IChatContextService
{
    private readonly ApplicationDbContext _context;
    private readonly ConversationOptions _options;
    private readonly ILogger<ChatContextService> _logger;

    public ChatContextService(
        ApplicationDbContext context,
        IOptions<ConversationOptions> options,
        ILogger<ChatContextService> logger)
    {
        _context = context;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ChatTurn>> GetSessionMessagesAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var messages = await LoadSessionMessagesAsync(conversationId, cancellationToken);

        if (messages.Count == 0)
        {
            return [];
        }

        var max = _options.MaxMessagesInAiContext;
        if (max > 0 && messages.Count > max)
        {
            _logger.LogInformation(
                "Session has {Total} messages; sending last {Max} to AI for conversation {Id}",
                messages.Count,
                max,
                conversationId);
            messages = messages.TakeLast(max).ToList();
        }

        return messages
            .Select(m => new ChatTurn(m.IsFromCustomer, m.Content, m.CreatedAt))
            .ToList();
    }

    public async Task<string> BuildPromptContextAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var turns = await GetSessionMessagesAsync(conversationId, cancellationToken);

        if (turns.Count == 0)
        {
            return string.Empty;
        }

        return FormatTurns(turns);
    }

    internal static string FormatTurns(IEnumerable<ChatTurn> turns) =>
        string.Join("\n", turns.Select(t =>
            $"{(t.IsFromCustomer ? "Customer" : "Shop")}: {t.Content}"));

    private async Task<List<ConversationMessage>> LoadSessionMessagesAsync(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var conversation = await _context.Conversations
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);

        if (conversation is null)
        {
            return [];
        }

        var query = _context.ConversationMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId);

        if (conversation.SessionContextSince.HasValue)
        {
            query = query.Where(m => m.CreatedAt >= conversation.SessionContextSince.Value);
        }

        return await query
            .OrderBy(m => m.CreatedAt)
            .ToListAsync(cancellationToken);
    }
}
