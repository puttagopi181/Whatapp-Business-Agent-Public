namespace WhatsAppAI.Application.DTOs;

/// <summary>
/// DTO for search operations
/// </summary>
public class SearchProductsDto
{
    public string Query { get; set; } = string.Empty;
    public decimal? MaxPrice { get; set; }
    public string? Category { get; set; }
    public int Limit { get; set; } = 5;
}

public class SearchResultsDto
{
    public List<ProductDto> Products { get; set; } = new();
    public int TotalCount { get; set; }
    public string SearchMethod { get; set; } = "keyword";
}
