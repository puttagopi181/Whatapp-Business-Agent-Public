using WhatsAppAI.Application.Models;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Application.Interfaces;

/// <summary>
/// Semantic Kernel agent with auto-invoked shop tools (catalog, cart, orders).
/// </summary>
public interface IWhatsAppAgentService
{
    bool IsEnabled { get; }

    Task<WhatsAppAgentResult> RunAsync(
        string customerPhone,
        string userMessage,
        ConversationSessionState session,
        IReadOnlyList<ChatTurn> chatHistory,
        string sessionStateContext,
        string ragConversationContext,
        Guid? conversationId = null,
        bool isFirstContact = false,
        ConversationIntent? classifiedIntent = null,
        CancellationToken cancellationToken = default);
}

public class WhatsAppAgentResult
{
    public string Intent { get; set; } = "agent";
    public List<string> TextMessages { get; set; } = [];
    public List<(string Url, string Caption)> Images { get; set; } = [];
    public List<(string Url, string Caption)> Videos { get; set; } = [];
    public List<(string Body, List<(string Id, string Title)> Buttons)> ButtonMessages { get; set; } = [];
    public List<(string Body, string ButtonText, List<(string Id, string Title, string Description)> Rows)> ListMessages { get; set; } = [];
    public int ProductsFound { get; set; }
    public int CartItemCount { get; set; }
    public Guid? OrderId { get; set; }
    public List<string> ToolsInvoked { get; set; } = [];

    /// <summary>True when the SK agent could not reach the LLM or produced no usable tool/output.</summary>
    public bool LlmUnavailable { get; set; }
}
