using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

namespace WhatsAppAI.Infrastructure.Services;

/// <summary>
/// Service for semantic product search using pgvector with keyword fallback.
/// </summary>
public class ProductSearchService : IProductSearchService
{
    private readonly ApplicationDbContext _context;
    private readonly IEmbeddingService _embeddingService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ProductSearchService> _logger;

    public ProductSearchService(
        ApplicationDbContext context,
        IEmbeddingService embeddingService,
        IConfiguration configuration,
        ILogger<ProductSearchService> logger)
    {
        _context = context;
        _embeddingService = embeddingService;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<List<Product>> SearchByEmbeddingAsync(float[] embedding, int limit = 5)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var queryVector = new Vector(embedding);

        _logger.LogInformation(
            "Vector search for tenant {TenantId} with limit {Limit}",
            tenantId,
            limit);

        return await _context.Products
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive && p.Embedding != null && p.StockQuantity > 0)
            .OrderBy(p => p.Embedding!.CosineDistance(queryVector))
            .Take(limit)
            .ToListAsync();
    }

    public async Task<(List<Product> Products, string SearchMethod)> SearchByCriteriaAsync(
        string query,
        decimal? maxPrice = null,
        string? category = null,
        int limit = 5)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            throw new ArgumentException("Query is required.", nameof(query));
        }

        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var normalizedLimit = limit <= 0 ? 5 : Math.Min(limit, 20);

        _logger.LogInformation(
            "Hybrid search - Query: {Query}, MaxPrice: {MaxPrice}, Category: {Category}, Limit: {Limit}",
            query,
            maxPrice,
            category,
            normalizedLimit);

        var hasEmbeddings = await _context.Products
            .AnyAsync(p => p.TenantId == tenantId && p.IsActive && p.Embedding != null);

        if (hasEmbeddings)
        {
            try
            {
                var searchText = query.Trim();
                var queryEmbedding = await _embeddingService.GenerateEmbeddingAsync(searchText);
                var queryVector = new Vector(queryEmbedding);

                var vectorQuery = _context.Products
                    .AsNoTracking()
                    .Where(p => p.TenantId == tenantId && p.IsActive && p.Embedding != null && p.StockQuantity > 0);

                if (maxPrice.HasValue)
                {
                    vectorQuery = vectorQuery.Where(p => p.Price <= maxPrice.Value);
                }

                if (ProductSearchScoring.ShouldApplyCategoryFilter(query, category))
                {
                    var normalizedCategory = category!.Trim();
                    vectorQuery = vectorQuery.Where(p => EF.Functions.ILike(p.Category, normalizedCategory));
                }

                var vectorResults = await vectorQuery
                    .OrderBy(p => p.Embedding!.CosineDistance(queryVector))
                    .Take(Math.Min(normalizedLimit * 3, 30))
                    .ToListAsync();

                vectorResults = ProductSearchScoring.ReRankByQueryFit(vectorResults, query);
                vectorResults = vectorResults.Take(normalizedLimit).ToList();

                vectorResults = await SupplementOccasionMatchesAsync(
                    tenantId, query, vectorResults, maxPrice, normalizedLimit);

                if (vectorResults.Count > 0)
                {
                    return (vectorResults, "vector");
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Vector search failed. Falling back to keyword search.");
            }
        }

        var keywordResults = await SearchByKeywordAsync(tenantId, query, maxPrice, category, normalizedLimit);
        keywordResults = ProductSearchScoring.ReRankByQueryFit(keywordResults, query);
        keywordResults = await SupplementOccasionMatchesAsync(
            tenantId, query, keywordResults, maxPrice, normalizedLimit);
        return (keywordResults, "keyword");
    }

    public async Task<List<Product>> ListActiveProductsAsync(int limit = 20, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var take = limit <= 0 ? 20 : Math.Min(limit, 50);

        return await _context.Products
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive && p.StockQuantity > 0)
            .OrderBy(p => p.Category)
            .ThenBy(p => p.Name)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<CatalogOverview> GetCatalogOverviewAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        var products = await _context.Products
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive && p.StockQuantity > 0)
            .OrderBy(p => p.Category)
            .ThenBy(p => p.Name)
            .ToListAsync(cancellationToken);

        if (products.Count == 0)
        {
            return new CatalogOverview();
        }

        var categories = products
            .GroupBy(p => string.IsNullOrWhiteSpace(p.Category) ? "Gifts" : p.Category.Trim())
            .OrderBy(g => g.Key)
            .Select(g => new CatalogCategorySummary
            {
                Name = g.Key,
                ProductCount = g.Count(),
                MinPrice = g.Min(p => p.GetEffectivePrice()),
                MaxPrice = g.Max(p => p.GetEffectivePrice()),
                SampleProducts = g.Take(4).Select(p => new CatalogProductHighlight
                {
                    Name = p.Name,
                    Price = p.GetEffectivePrice(),
                    ShortDescription = TruncateOverviewText(
                        !string.IsNullOrWhiteSpace(p.AiSummary) ? p.AiSummary! : p.Description, 80)
                }).ToList()
            })
            .ToList();

        return new CatalogOverview
        {
            TotalInStockProducts = products.Count,
            MinPrice = products.Min(p => p.GetEffectivePrice()),
            MaxPrice = products.Max(p => p.GetEffectivePrice()),
            Categories = categories
        };
    }

    public async Task<List<Product>> GetSimilarProductsAsync(
        Guid productId,
        int limit = 5,
        CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var take = limit <= 0 ? 5 : Math.Min(limit, 10);

        var source = await _context.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.Id == productId && p.TenantId == tenantId && p.IsActive && p.StockQuantity > 0,
                cancellationToken);

        if (source is null)
        {
            return [];
        }

        if (source.Embedding is { Length: > 0 })
        {
            try
            {
                var queryVector = new Vector(source.Embedding);
                var similar = await _context.Products
                    .AsNoTracking()
                    .Where(p => p.TenantId == tenantId && p.IsActive && p.StockQuantity > 0
                        && p.Id != productId && p.Embedding != null)
                    .OrderBy(p => p.Embedding!.CosineDistance(queryVector))
                    .Take(take)
                    .ToListAsync(cancellationToken);

                if (similar.Count > 0)
                {
                    return similar;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Similar-product vector search failed for {ProductId}", productId);
            }
        }

        return await _context.Products
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive && p.StockQuantity > 0 && p.Id != productId
                && p.Category == source.Category)
            .OrderBy(p => p.Price)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    private static string TruncateOverviewText(string text, int max) =>
        text.Length <= max ? text : text[..max] + "...";

    private async Task<List<Product>> SearchByKeywordAsync(
        Guid tenantId,
        string query,
        decimal? maxPrice,
        string? category,
        int limit)
    {
        var normalizedQuery = query.Trim();

        var productsQuery = _context.Products
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive && p.StockQuantity > 0);

        if (maxPrice.HasValue)
        {
            productsQuery = productsQuery.Where(p => p.Price <= maxPrice.Value);
        }

        if (ProductSearchScoring.ShouldApplyCategoryFilter(normalizedQuery, category))
        {
            var normalizedCategory = category!.Trim();
            productsQuery = productsQuery.Where(p => EF.Functions.ILike(p.Category, normalizedCategory));
        }

        var candidates = await productsQuery.ToListAsync();

        return candidates
            .Where(p => ProductSearchScoring.MatchesKeywordQuery(p, normalizedQuery))
            .OrderByDescending(p => ProductSearchScoring.ScoreSemanticFit(
                p, ProductSearchScoring.ExtractMeaningfulTerms(normalizedQuery)))
            .ThenBy(p => p.Price)
            .Take(limit)
            .ToList();
    }

    private async Task<List<Product>> SupplementOccasionMatchesAsync(
        Guid tenantId,
        string query,
        List<Product> results,
        decimal? maxPrice,
        int limit)
    {
        if (results.Count >= limit)
        {
            return results;
        }

        var terms = ProductSearchScoring.ExtractMeaningfulTerms(query);
        if (terms.Count == 0)
        {
            return results;
        }

        var existingIds = results.Select(p => p.Id).ToHashSet();
        var candidates = await _context.Products
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive && p.StockQuantity > 0)
            .ToListAsync();

        var extras = candidates
            .Where(p => !existingIds.Contains(p.Id))
            .Where(p => !maxPrice.HasValue || p.Price <= maxPrice.Value)
            .Select(p => (Product: p, Score: ProductSearchScoring.ScoreSemanticFit(p, terms)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Product.Price)
            .Take(limit - results.Count)
            .Select(x => x.Product)
            .ToList();

        results.AddRange(extras);
        return results;
    }

    public async Task<List<Product>> GetProductsByIdsAsync(
        IReadOnlyList<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
        {
            return [];
        }

        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var idSet = productIds.Distinct().ToList();

        return await _context.Products
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive && idSet.Contains(p.Id))
            .ToListAsync(cancellationToken);
    }
}
