namespace WhatsAppAI.Domain.Interfaces;

public interface IAIConversationService
{
    Task<ConversationIntent> ExtractIntentAsync(
        string message,
        string? conversationContext = null,
        CancellationToken cancellationToken = default);
}

public class ConversationIntent
{
    public string Intent { get; set; } = "help";
    public string? SearchQuery { get; set; }
    public decimal? MaxPrice { get; set; }
    public string? Category { get; set; }
    public string? ProductReference { get; set; }
    public string? ReplyText { get; set; }
    /// <summary>When true, search/list responses include photos for every item in the shortlist.</summary>
    public bool IncludeAllMedia { get; set; }
    /// <summary>When true, customer is starting a new shopping topic — clear stale cart if not in checkout.</summary>
    public bool RecommendFreshSession { get; set; }
    /// <summary>When intent is select_payment_method: cod or razorpay.</summary>
    public string? PaymentMethod { get; set; }
}
