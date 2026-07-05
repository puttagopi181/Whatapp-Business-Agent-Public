namespace WhatsAppAI.Application.DTOs;

public class ShopSettingsDto
{
    public string ServiceAreaLabel { get; set; } = string.Empty;
    public List<string> ServedPincodes { get; set; } = [];
    public int LowStockThreshold { get; set; } = 5;
    public int OrderCancelWindowMinutes { get; set; } = 30;
    public string? ShopAddress { get; set; }
    public string? ShopPhone { get; set; }
    public string? TemplateOrderPacked { get; set; }
    public string? TemplateOrderShipped { get; set; }
    public string? TemplateOrderDelivered { get; set; }
}

public class UpdateShopSettingsDto
{
    public string ServiceAreaLabel { get; set; } = string.Empty;
    public List<string> ServedPincodes { get; set; } = [];
    public int LowStockThreshold { get; set; } = 5;
    public int OrderCancelWindowMinutes { get; set; } = 30;
    public string? ShopAddress { get; set; }
    public string? ShopPhone { get; set; }
    public string? TemplateOrderPacked { get; set; }
    public string? TemplateOrderShipped { get; set; }
    public string? TemplateOrderDelivered { get; set; }
}

public class LowStockProductDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public int StockQuantity { get; set; }
}
