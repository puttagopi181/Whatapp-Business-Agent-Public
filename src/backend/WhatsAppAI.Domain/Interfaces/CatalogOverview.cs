namespace WhatsAppAI.Domain.Interfaces;

public class CatalogOverview
{
    public int TotalInStockProducts { get; set; }
    public decimal MinPrice { get; set; }
    public decimal MaxPrice { get; set; }
    public string ServiceAreaLabel { get; set; } = string.Empty;
    public IReadOnlyList<CatalogCategorySummary> Categories { get; set; } = [];
}

public class CatalogCategorySummary
{
    public string Name { get; set; } = string.Empty;
    public int ProductCount { get; set; }
    public decimal MinPrice { get; set; }
    public decimal MaxPrice { get; set; }
    public IReadOnlyList<CatalogProductHighlight> SampleProducts { get; set; } = [];
}

public class CatalogProductHighlight
{
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string? ShortDescription { get; set; }
}
