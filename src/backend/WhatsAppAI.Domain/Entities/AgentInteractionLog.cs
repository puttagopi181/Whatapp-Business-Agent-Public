namespace WhatsAppAI.Domain.Entities;

public class AgentInteractionLog : BaseEntity
{
    public Guid? ConversationId { get; set; }
    public string CustomerPhoneNumber { get; set; } = string.Empty;
    public string IncomingMessage { get; set; } = string.Empty;
    public string Intent { get; set; } = string.Empty;
    public string ToolsInvokedJson { get; set; } = "[]";
    public int ProductsFound { get; set; }
    public int CartItemCount { get; set; }
    public Guid? OrderId { get; set; }
    public string SearchMethod { get; set; } = string.Empty;
    public int ResponseMessageCount { get; set; }
}
