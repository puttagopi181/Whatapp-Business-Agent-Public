namespace WhatsAppAI.Domain.Interfaces;

using WhatsAppAI.Domain.Entities;

/// <summary>
/// Interface for product search service using semantic search
/// </summary>
public interface IProductSearchService
{
    Task<List<Product>> SearchByEmbeddingAsync(float[] embedding, int limit = 5);
    Task<(List<Product> Products, string SearchMethod)> SearchByCriteriaAsync(
        string query,
        decimal? maxPrice = null,
        string? category = null,
        int limit = 5);

    Task<List<Product>> ListActiveProductsAsync(int limit = 20, CancellationToken cancellationToken = default);

    Task<CatalogOverview> GetCatalogOverviewAsync(CancellationToken cancellationToken = default);

    Task<List<Product>> GetSimilarProductsAsync(Guid productId, int limit = 5, CancellationToken cancellationToken = default);

    /// <summary>Loads products by id for the current tenant (order not preserved).</summary>
    Task<List<Product>> GetProductsByIdsAsync(IReadOnlyList<Guid> productIds, CancellationToken cancellationToken = default);
}
