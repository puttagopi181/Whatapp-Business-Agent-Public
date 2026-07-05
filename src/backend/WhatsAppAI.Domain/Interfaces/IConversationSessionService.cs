using WhatsAppAI.Domain.Entities;

namespace WhatsAppAI.Domain.Interfaces;

public interface IConversationSessionService
{
    Task<Conversation> GetOrCreateConversationAsync(
        string customerPhoneNumber,
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<ConversationSessionState> GetSessionStateAsync(
        Conversation conversation,
        CancellationToken cancellationToken = default);

    Task SaveSessionStateAsync(
        Conversation conversation,
        ConversationSessionState state,
        CancellationToken cancellationToken = default);

    Task AddMessageAsync(
        Conversation conversation,
        string senderPhoneNumber,
        string content,
        bool isFromCustomer,
        MessageType messageType = MessageType.Text,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConversationMessage>> GetRecentMessagesAsync(
        Guid conversationId,
        int limit = 30,
        CancellationToken cancellationToken = default);

    Task<int> GetCustomerMessageCountAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default);

    Task<int> GetCustomerMessageCountSinceContextAsync(
        Conversation conversation,
        CancellationToken cancellationToken = default);

    Task ResetSessionAsync(
        Conversation conversation,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Clears cart/delivery/search state and removes prior chat messages from AI context.
    /// </summary>
    /// <param name="deleteAllMessages">
    /// When true (admin reset), wipes the entire transcript. Otherwise keeps the latest inbound message.
    /// </param>
    Task StartFreshSessionAsync(
        Conversation conversation,
        bool deleteAllMessages = false,
        CancellationToken cancellationToken = default);

    Task StartFreshSessionByConversationIdAsync(
        Guid conversationId,
        bool deleteAllMessages = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resets session if the customer has been idle longer than configured expiry.
    /// Call after recording the inbound message; pass idle duration from before that message.
    /// </summary>
    Task<bool> TryResetExpiredSessionAsync(
        Conversation conversation,
        TimeSpan idleBeforeMessage,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resets session when a greeting arrives after a short gap — mimics "deleted chat, hi again".
    /// </summary>
    Task<bool> TryFreshStartOnGreetingAsync(
        Conversation conversation,
        ConversationSessionState session,
        string classifiedIntent,
        TimeSpan idleBeforeMessage,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Clears stale cart when AI classifies the message as a new shopping topic.
    /// </summary>
    Task<bool> TryFreshStartForNewShoppingAsync(
        Conversation conversation,
        ConversationSessionState session,
        bool recommendFreshSession,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes all conversation messages for every customer and resets session state.
    /// Requires EnableTestingDataReset in Conversation options.
    /// </summary>
    Task<ClearAllTestingMessagesResult> ClearAllMessagesForTestingAsync(
        CancellationToken cancellationToken = default);
}

public class ClearAllTestingMessagesResult
{
    public int MessagesDeleted { get; set; }
    public int ConversationsReset { get; set; }
    public int QueuedMessagesDeleted { get; set; }
    public int ProcessedWebhookEntriesDeleted { get; set; }
}

public class ConversationSessionState
{
    public List<CartItemState> Cart { get; set; } = [];
    public List<SearchResultItemState> LastSearchResults { get; set; } = [];
    public DeliveryAddressState Delivery { get; set; } = new();
    public string LastSearchQuery { get; set; } = string.Empty;
    public bool LastResultsFromCatalogList { get; set; }
    public Guid? LastFocusedProductId { get; set; }
    /// <summary>Customer must pick COD or online pay before the order is placed.</summary>
    public bool AwaitingPaymentMethod { get; set; }
}

public class DeliveryAddressState
{
    public string RecipientName { get; set; } = string.Empty;
    public string AddressLine { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Pincode { get; set; } = string.Empty;
    public string? Landmark { get; set; }
    /// <summary>10-digit Indian mobile for delivery contact (mandatory before order).</summary>
    public string ContactPhone { get; set; } = string.Empty;
    public string? ExpectedDeliveryDate { get; set; }
    public string? DeliverySlot { get; set; }

    public bool HasAnyField =>
        !string.IsNullOrWhiteSpace(RecipientName)
        || !string.IsNullOrWhiteSpace(AddressLine)
        || !string.IsNullOrWhiteSpace(City)
        || !string.IsNullOrWhiteSpace(Pincode)
        || !string.IsNullOrWhiteSpace(ExpectedDeliveryDate);
}

public class CartItemState
{
    public Guid ProductId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public string? PersonalizationNotes { get; set; }
}

public class SearchResultItemState
{
    public int Index { get; set; }
    public Guid ProductId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal ListPrice { get; set; }
    public decimal? DiscountPercent { get; set; }
    public int StockQuantity { get; set; }
    public string ImageUrl { get; set; } = string.Empty;
    public string VideoUrl { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}
