namespace WhatsAppAI.Application.DTOs;

public class ProductDimensionsDto
{
    public decimal? LengthCm { get; set; }
    public decimal? WidthCm { get; set; }
    public decimal? HeightCm { get; set; }
    public decimal? WeightGrams { get; set; }
}

public class CreateProductDto
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Material { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = new();
    public decimal ListPrice { get; set; }
    public decimal Price { get; set; }
    public decimal? DiscountPercent { get; set; }
    public int StockQuantity { get; set; }
    public Guid? CategoryId { get; set; }
    public string ImageUrl { get; set; } = string.Empty;
    public List<string> ImageUrls { get; set; } = new();
    public List<string> VideoUrls { get; set; } = new();
    public ProductDimensionsDto? Dimensions { get; set; }
    public string? AiSummary { get; set; }
    public bool IsActive { get; set; } = true;
    public bool RegenerateEmbedding { get; set; } = true;
}

public class UpdateProductDto : CreateProductDto
{
}

public class ProductDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Material { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = new();
    public decimal ListPrice { get; set; }
    public decimal Price { get; set; }
    public decimal? DiscountPercent { get; set; }
    public int StockQuantity { get; set; }
    public Guid? CategoryId { get; set; }
    public string ImageUrl { get; set; } = string.Empty;
    public List<string> ImageUrls { get; set; } = new();
    public List<string> VideoUrls { get; set; } = new();
    public ProductDimensionsDto? Dimensions { get; set; }
    public string? AiSummary { get; set; }
    public bool HasEmbedding { get; set; }
    /// <summary>Set on create/update when embedding was requested but failed.</summary>
    public string? EmbeddingWarning { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class GenerateAiSummaryRequestDto
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Material { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = new();
    public ProductDimensionsDto? Dimensions { get; set; }
}

public class GenerateAiSummaryResponseDto
{
    public string Summary { get; set; } = string.Empty;
}

public class ImageUploadResponseDto
{
    public string Url { get; set; } = string.Empty;
    public string PublicId { get; set; } = string.Empty;
}
