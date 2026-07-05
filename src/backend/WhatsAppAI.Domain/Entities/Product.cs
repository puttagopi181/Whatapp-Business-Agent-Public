namespace WhatsAppAI.Domain.Entities;

/// <summary>
/// Product entity with vector embedding support for semantic search
/// </summary>
public class Product : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public Guid? CategoryId { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Material { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = new();
    /// <summary>Original/MRP price before discount (for future promotions).</summary>
    public decimal ListPrice { get; set; }
    /// <summary>Current selling price shown to customers.</summary>
    public decimal Price { get; set; }
    /// <summary>Optional discount percentage (0–100). Reserved for shop-wide or product promos.</summary>
    public decimal? DiscountPercent { get; set; }
    public int StockQuantity { get; set; }
    public string ImageUrl { get; set; } = string.Empty;
    public List<string> ImageUrls { get; set; } = new();
    public List<string> VideoUrls { get; set; } = new();
    public decimal? LengthCm { get; set; }
    public decimal? WidthCm { get; set; }
    public decimal? HeightCm { get; set; }
    public decimal? WeightGrams { get; set; }
    public string? AiSummary { get; set; }

    /// <summary>
    /// Vector embedding for semantic search (1536 dimensions for OpenAI text-embedding-3-small)
    /// </summary>
    public float[]? Embedding { get; set; }

    public bool IsActive { get; set; } = true;

    public ProductCategory? ProductCategory { get; set; }

    public decimal GetEffectivePrice() => Price;

    public string GetPrimaryImageUrl()
    {
        var fromList = ImageUrls.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u));
        if (!string.IsNullOrWhiteSpace(fromList))
        {
            return fromList.Trim();
        }

        return string.IsNullOrWhiteSpace(ImageUrl) ? string.Empty : ImageUrl.Trim();
    }

    public string? GetPrimaryVideoUrl()
    {
        var video = VideoUrls.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u));
        return string.IsNullOrWhiteSpace(video) ? null : video.Trim();
    }

    public static string GetEmbeddingContent(Product product)
    {
        var dimensions = product.LengthCm.HasValue || product.WidthCm.HasValue || product.HeightCm.HasValue
            ? $"size {product.LengthCm}x{product.WidthCm}x{product.HeightCm} cm weight {product.WeightGrams}g"
            : string.Empty;

        // Lead with admin + AI descriptions so semantic search matches gift intent, not shelf category alone.
        var parts = new[]
        {
            product.Description,
            product.AiSummary ?? string.Empty,
            product.Name,
            string.Join(" ", product.Tags),
            product.Brand,
            product.Material,
            product.Color,
            product.Category,
            product.Version,
            dimensions,
            "gift present occasion romantic birthday anniversary wedding valentine"
        };

        return string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }
}
