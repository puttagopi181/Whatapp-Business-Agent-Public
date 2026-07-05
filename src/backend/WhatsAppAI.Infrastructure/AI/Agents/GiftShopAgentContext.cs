using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Infrastructure.AI.Agents;

/// <summary>
/// Per-request state for SK tool side-effects (session, outbound WhatsApp payloads).
/// </summary>
public class GiftShopAgentContext
{
    public string CustomerPhone { get; private set; } = string.Empty;
    public Guid? ConversationId { get; private set; }
    public string UserMessage { get; private set; } = string.Empty;
    public string ConversationContext { get; private set; } = string.Empty;
    public ConversationSessionState Session { get; private set; } = new();
    public ConversationIntent? ClassifiedIntent { get; private set; }
    public bool IsFirstContact { get; private set; }

    public List<string> TextMessages { get; } = [];
    public List<(string Url, string Caption)> Images { get; } = [];
    public List<(string Url, string Caption)> Videos { get; } = [];
    public List<(string Body, List<(string Id, string Title)> Buttons)> ButtonMessages { get; } = [];
    public List<(string Body, string ButtonText, List<(string Id, string Title, string Description)> Rows)> ListMessages { get; } = [];
    public List<string> ToolsInvoked { get; } = [];
    public HashSet<int> CartAddsThisTurn { get; } = [];
    public Guid? OrderId { get; set; }
    public int ProductsFound { get; set; }

    public void Bind(
        string customerPhone,
        ConversationSessionState session,
        string userMessage,
        string conversationContext,
        Guid? conversationId = null,
        ConversationIntent? classifiedIntent = null,
        bool isFirstContact = false)
    {
        CustomerPhone = customerPhone;
        Session = session;
        UserMessage = userMessage;
        ConversationContext = conversationContext;
        ConversationId = conversationId;
        ClassifiedIntent = classifiedIntent;
        IsFirstContact = isFirstContact;
        TextMessages.Clear();
        Images.Clear();
        Videos.Clear();
        ButtonMessages.Clear();
        ListMessages.Clear();
        ToolsInvoked.Clear();
        CartAddsThisTurn.Clear();
        OrderId = null;
        ProductsFound = 0;
    }

    public void RecordTool(string name) => ToolsInvoked.Add(name);

    /// <summary>Clears outbound product cards from a previous list/search in the same turn.</summary>
    public void ResetProductDisplay()
    {
        TextMessages.Clear();
        Images.Clear();
        Videos.Clear();
        ButtonMessages.Clear();
        ListMessages.Clear();
    }

}
