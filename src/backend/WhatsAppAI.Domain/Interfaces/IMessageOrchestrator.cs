namespace WhatsAppAI.Domain.Interfaces;

public interface IMessageOrchestrator
{
    Task<MessageOrchestratorResult> ProcessIncomingMessageAsync(
        string customerPhoneNumber,
        string messageText,
        bool sendWhatsAppResponses = true,
        CancellationToken cancellationToken = default);
}

public class MessageOrchestratorResult
{
    public string Intent { get; set; } = string.Empty;
    public string SearchMethod { get; set; } = string.Empty;
    public List<string> ResponseMessages { get; set; } = [];
    public List<(string Url, string Caption)> Images { get; set; } = [];
    public List<(string Url, string Caption)> Videos { get; set; } = [];
    public List<(string Body, List<(string Id, string Title)> Buttons)> ButtonMessages { get; set; } = [];
    public List<(string Body, string ButtonText, List<(string Id, string Title, string Description)> Rows)> ListMessages { get; set; } = [];
    public List<string> ToolsInvoked { get; set; } = [];
    public int ProductsFound { get; set; }
    public int CartItemCount { get; set; }
    public Guid? OrderId { get; set; }
}
