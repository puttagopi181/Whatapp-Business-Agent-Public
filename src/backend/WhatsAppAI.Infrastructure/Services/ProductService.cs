using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.AI;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

namespace WhatsAppAI.Infrastructure.Services;

public class ProductService : IProductService
{
    private readonly ApplicationDbContext _context;
    private readonly IEmbeddingService _embeddingService;
    private readonly AIOptions _aiOptions;
    private readonly GitHubModelsClient? _gitHubModelsClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ProductService> _logger;

    public ProductService(
        ApplicationDbContext context,
        IEmbeddingService embeddingService,
        AIOptions aiOptions,
        IConfiguration configuration,
        ILogger<ProductService> logger,
        GitHubModelsClient? gitHubModelsClient = null)
    {
        _context = context;
        _embeddingService = embeddingService;
        _aiOptions = aiOptions;
        _gitHubModelsClient = gitHubModelsClient;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ProductDto>> GetAllAsync(Guid? categoryId = null, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        var query = _context.Products
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId);

        if (categoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == categoryId.Value);
        }

        var products = await query
            .OrderByDescending(p => p.UpdatedAt)
            .ToListAsync(cancellationToken);

        return products.Select(MapToDto).ToList();
    }

    public async Task<ProductDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        var product = await _context.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, cancellationToken);

        return product is null ? null : MapToDto(product);
    }

    public async Task<ProductDto> CreateAsync(CreateProductDto dto, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var now = DateTime.UtcNow;

        var product = MapFromDto(dto);
        product.Id = Guid.NewGuid();
        product.TenantId = tenantId;
        product.CreatedAt = now;
        product.UpdatedAt = now;
        await EnsureUniqueSkuAsync(product, tenantId, cancellationToken);
        await ResolveCategoryAsync(product, tenantId, cancellationToken);
        SyncPrimaryImage(product);
        NormalizePricing(product);

        _context.Products.Add(product);
        await _context.SaveChangesAsync(cancellationToken);

        string? embeddingWarning = null;
        if (dto.RegenerateEmbedding && _aiOptions.IsConfigured)
        {
            embeddingWarning = await TryGenerateAndSaveEmbeddingAsync(product, cancellationToken);
        }
        else if (dto.RegenerateEmbedding && !_aiOptions.IsConfigured)
        {
            embeddingWarning = "AI:ApiKey is not configured — embedding was skipped.";
            _logger.LogWarning("Embedding skipped for {Name}: AI not configured.", product.Name);
        }

        _logger.LogInformation("Created product {ProductId}: {Name}", product.Id, product.Name);

        var result = MapToDto(product);
        result.EmbeddingWarning = embeddingWarning;
        return result;
    }

    public async Task<ProductDto?> UpdateAsync(Guid id, UpdateProductDto dto, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        var product = await _context.Products
            .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, cancellationToken);

        if (product is null)
        {
            return null;
        }

        var previousName = product.Name;
        var previousDescription = product.Description;
        var previousTags = product.Tags.ToList();
        var previousCategory = product.Category;
        var previousAiSummary = product.AiSummary;

        ApplyDto(product, dto);
        product.UpdatedAt = DateTime.UtcNow;
        await EnsureUniqueSkuAsync(product, tenantId, cancellationToken, product.Id);
        await ResolveCategoryAsync(product, tenantId, cancellationToken);
        SyncPrimaryImage(product);
        NormalizePricing(product);

        var searchContentChanged =
            previousName != product.Name ||
            previousDescription != product.Description ||
            previousCategory != product.Category ||
            previousAiSummary != product.AiSummary ||
            !previousTags.SequenceEqual(product.Tags);

        string? embeddingWarning = null;
        var shouldReindex = dto.RegenerateEmbedding || searchContentChanged;
        if (shouldReindex && _aiOptions.IsConfigured)
        {
            embeddingWarning = await TryGenerateAndSaveEmbeddingAsync(product, cancellationToken);
        }
        else if (shouldReindex && !_aiOptions.IsConfigured)
        {
            embeddingWarning = "AI:ApiKey is not configured — embedding was skipped.";
        }

        await _context.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Updated product {ProductId}: {Name}", product.Id, product.Name);

        var result = MapToDto(product);
        result.EmbeddingWarning = embeddingWarning;
        return result;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        var product = await _context.Products
            .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, cancellationToken);

        if (product is null)
        {
            return false;
        }

        product.IsDeleted = true;
        product.IsActive = false;
        product.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<string> GenerateAiSummaryAsync(
        GenerateAiSummaryRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (!_aiOptions.IsConfigured || _gitHubModelsClient is null)
        {
            return BuildFallbackSummary(request);
        }

        var dimensions = request.Dimensions is not null
            ? $"Dimensions: {request.Dimensions.LengthCm}x{request.Dimensions.WidthCm}x{request.Dimensions.HeightCm} cm, {request.Dimensions.WeightGrams}g."
            : string.Empty;

        var systemPrompt =
            "You write concise product summaries for a gift shop WhatsApp bot. " +
            "Write 2-3 sentences describing who this gift is ideal for, the occasion, and why someone would buy it. " +
            "Include gift keywords naturally (wife, husband, birthday, anniversary, romantic, etc.). " +
            "Plain text only, no markdown.";

        var userMessage =
            $"Product: {request.Name}\n" +
            $"Brand: {request.Brand}\nVersion: {request.Version}\n" +
            $"Category: {request.Category}\nMaterial: {request.Material}\nColor: {request.Color}\n" +
            $"Tags: {string.Join(", ", request.Tags)}\n" +
            $"Description: {request.Description}\n{dimensions}";

        try
        {
            var summary = await _gitHubModelsClient.ChatCompleteAsync(systemPrompt, userMessage, cancellationToken);
            return summary.Trim().Trim('"');
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "AI summary generation failed; using fallback.");
            return BuildFallbackSummary(request);
        }
    }

    public async Task RegenerateEmbeddingAsync(Product product, CancellationToken cancellationToken = default)
    {
        product.Embedding = await _embeddingService.GenerateProductEmbeddingAsync(product);
        product.UpdatedAt = DateTime.UtcNow;
    }

    private async Task<string?> TryGenerateAndSaveEmbeddingAsync(
        Product product,
        CancellationToken cancellationToken)
    {
        try
        {
            await RegenerateEmbeddingAsync(product, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            _logger.LogInformation(
                "Embedding stored for product {ProductId} ({Dimensions} dimensions).",
                product.Id,
                product.Embedding?.Length ?? 0);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Embedding not stored for product {ProductId}.", product.Id);
            return $"Product saved but AI embedding failed: {ex.Message}. Use 'Index for AI search' or save again.";
        }
    }

    private static string BuildFallbackSummary(GenerateAiSummaryRequestDto request)
    {
        var tags = request.Tags.Count > 0 ? string.Join(", ", request.Tags) : "gifts";
        return $"{request.Name} is a {request.Category.ToLowerInvariant()} gift ideal for {tags}. {Truncate(request.Description, 180)}";
    }

    private static void ApplyDto(Product product, CreateProductDto dto)
    {
        product.Name = dto.Name.Trim();
        product.Description = dto.Description.Trim();
        product.Category = dto.Category.Trim();
        product.Brand = dto.Brand.Trim();
        product.Version = dto.Version.Trim();
        product.Sku = dto.Sku.Trim();
        product.Material = dto.Material.Trim();
        product.Color = dto.Color.Trim();
        product.Tags = dto.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        product.ListPrice = dto.ListPrice;
        product.Price = dto.Price;
        product.DiscountPercent = dto.DiscountPercent;
        product.StockQuantity = dto.StockQuantity;
        product.CategoryId = dto.CategoryId;
        product.ImageUrl = dto.ImageUrl.Trim();
        product.ImageUrls = dto.ImageUrls.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).ToList();
        product.VideoUrls = dto.VideoUrls.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).ToList();
        product.AiSummary = string.IsNullOrWhiteSpace(dto.AiSummary) ? null : dto.AiSummary.Trim();
        product.IsActive = dto.IsActive;

        if (dto.Dimensions is not null)
        {
            product.LengthCm = dto.Dimensions.LengthCm;
            product.WidthCm = dto.Dimensions.WidthCm;
            product.HeightCm = dto.Dimensions.HeightCm;
            product.WeightGrams = dto.Dimensions.WeightGrams;
        }
    }

    private static Product MapFromDto(CreateProductDto dto)
    {
        var product = new Product();
        ApplyDto(product, dto);
        return product;
    }

    private static void SyncPrimaryImage(Product product)
    {
        if (product.ImageUrls.Count == 0 && !string.IsNullOrWhiteSpace(product.ImageUrl))
        {
            product.ImageUrls = [product.ImageUrl];
        }
        else if (product.ImageUrls.Count > 0 && string.IsNullOrWhiteSpace(product.ImageUrl))
        {
            product.ImageUrl = product.ImageUrls[0];
        }
    }

    public static ProductDto MapToDto(Product product) => new()
    {
        Id = product.Id,
        Name = product.Name,
        Description = product.Description,
        Category = product.Category,
        Brand = product.Brand,
        Version = product.Version,
        Sku = product.Sku,
        Material = product.Material,
        Color = product.Color,
        Tags = product.Tags,
        ListPrice = product.ListPrice,
        Price = product.GetEffectivePrice(),
        DiscountPercent = product.DiscountPercent,
        StockQuantity = product.StockQuantity,
        CategoryId = product.CategoryId,
        ImageUrl = product.GetPrimaryImageUrl(),
        ImageUrls = product.ImageUrls,
        VideoUrls = product.VideoUrls,
        Dimensions = new ProductDimensionsDto
        {
            LengthCm = product.LengthCm,
            WidthCm = product.WidthCm,
            HeightCm = product.HeightCm,
            WeightGrams = product.WeightGrams
        },
        AiSummary = product.AiSummary,
        HasEmbedding = product.Embedding is not null && product.Embedding.Length > 0,
        IsActive = product.IsActive,
        CreatedAt = product.CreatedAt,
        UpdatedAt = product.UpdatedAt
    };

    private static void NormalizePricing(Product product)
    {
        if (product.ListPrice <= 0)
        {
            product.ListPrice = product.Price;
        }

        if (product.DiscountPercent is null && product.ListPrice > product.Price && product.ListPrice > 0)
        {
            product.DiscountPercent = Math.Round((1 - product.Price / product.ListPrice) * 100, 2);
        }
    }

    private async Task EnsureUniqueSkuAsync(
        Product product,
        Guid tenantId,
        CancellationToken cancellationToken,
        Guid? excludeProductId = null)
    {
        if (string.IsNullOrWhiteSpace(product.Sku))
        {
            product.Sku = $"GS-{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        }
        else
        {
            product.Sku = product.Sku.Trim().ToUpperInvariant();
        }

        var exists = await _context.Products.AnyAsync(
            p => p.TenantId == tenantId &&
                 p.Sku == product.Sku &&
                 (!excludeProductId.HasValue || p.Id != excludeProductId.Value),
            cancellationToken);

        if (exists)
        {
            throw new InvalidOperationException($"Product ID (SKU) '{product.Sku}' already exists for this shop.");
        }
    }

    private async Task ResolveCategoryAsync(Product product, Guid tenantId, CancellationToken cancellationToken)
    {
        if (product.CategoryId.HasValue)
        {
            var cat = await _context.ProductCategories
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == product.CategoryId && c.TenantId == tenantId, cancellationToken);

            if (cat is not null)
            {
                product.Category = cat.Name;
                return;
            }
        }

        if (!string.IsNullOrWhiteSpace(product.Category))
        {
            product.Category = product.Category.Trim();
        }
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "...";
}
