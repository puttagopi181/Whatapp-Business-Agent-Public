using WhatsAppAI.Application.DTOs;

namespace WhatsAppAI.Application.Interfaces;

public interface ICategoryService
{
    Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<CategoryDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<CategoryDto> CreateAsync(CreateCategoryDto dto, CancellationToken cancellationToken = default);
    Task<CategoryDto?> UpdateAsync(Guid id, UpdateCategoryDto dto, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface IConversationQueryService
{
    Task<IReadOnlyList<ConversationSummaryDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<ConversationDetailDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface IChatContextService
{
    /// <summary>
    /// All messages in the current session (since reset), in order — for SK ChatHistory.
    /// </summary>
    Task<IReadOnlyList<Models.ChatTurn>> GetSessionMessagesAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Formatted transcript of the current session for intent classification and RAG prompts.
    /// </summary>
    Task<string> BuildPromptContextAsync(Guid conversationId, CancellationToken cancellationToken = default);
}

public interface IProductRagService
{
    Task<string> GenerateSearchIntroAsync(
        string userQuery,
        IReadOnlyList<Domain.Entities.Product> products,
        string conversationContext,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GenerateProductCaptionsAsync(
        string userQuery,
        IReadOnlyList<Domain.Entities.Product> products,
        string conversationContext,
        CancellationToken cancellationToken = default);

    Task<string> GenerateCartAddReplyAsync(
        string userMessage,
        string productName,
        string cartSummary,
        string conversationContext,
        CancellationToken cancellationToken = default);

    Task<string> GenerateCartClearReplyAsync(
        string userMessage,
        bool hadItems,
        string conversationContext,
        CancellationToken cancellationToken = default);

    Task<string> GenerateCartViewReplyAsync(
        string userMessage,
        string cartSummary,
        string conversationContext,
        CancellationToken cancellationToken = default);

    Task<string> GenerateNoResultsReplyAsync(
        string userQuery,
        string conversationContext,
        CancellationToken cancellationToken = default);

    Task<string> GenerateConversationalReplyAsync(
        string userMessage,
        string conversationContext,
        string? catalogContext,
        ConversationReplyScenario scenario,
        CancellationToken cancellationToken = default);

    Task<string> GenerateWelcomeReplyAsync(
        string customerMessage,
        Domain.Interfaces.CatalogOverview overview,
        CancellationToken cancellationToken = default);

    Task<string> GenerateReturningWelcomeReplyAsync(
        string customerMessage,
        string latestOrderSummary,
        Domain.Interfaces.CatalogOverview overview,
        string conversationContext,
        CancellationToken cancellationToken = default);

    Task<string> GenerateProductSelectionPromptAsync(
        string userMessage,
        int productCount,
        bool hasItemsInCart,
        string conversationContext,
        IReadOnlyList<string>? productNames = null,
        CancellationToken cancellationToken = default);

    Task<string> GenerateSessionResetReplyAsync(
        string userMessage,
        bool hadCartItems,
        CancellationToken cancellationToken = default);
}

public enum ConversationReplyScenario
{
    Welcome,
    GeneralChat,
    ProductQuestion,
    OffTopic
}
