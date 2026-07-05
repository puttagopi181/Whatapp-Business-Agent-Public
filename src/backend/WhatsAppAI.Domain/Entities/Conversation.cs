namespace WhatsAppAI.Domain.Entities;

/// <summary>
/// Conversation entity for WhatsApp message history
/// </summary>
public class Conversation : BaseEntity
{
    public string CustomerPhoneNumber { get; set; } = string.Empty;
    public List<ConversationMessage> Messages { get; set; } = new();
    public DateTime LastMessageAt { get; set; }

    /// <summary>
    /// JSON session state: cart, lastSearchResults, etc.
    /// </summary>
    public string? SessionState { get; set; }

    /// <summary>
    /// When set, AI context and summarization only include messages at or after this time.
    /// Updated on session reset / fresh start.
    /// </summary>
    public DateTime? SessionContextSince { get; set; }
}

public class ConversationMessage : BaseEntity
{
    public Guid ConversationId { get; set; }
    public string SenderPhoneNumber { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public MessageType MessageType { get; set; } = MessageType.Text;
    public bool IsFromCustomer { get; set; }
    public Conversation? Conversation { get; set; }
}

public enum MessageType
{
    Text,
    Image,
    Button,
    List
}
