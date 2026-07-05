namespace WhatsAppAI.Domain.Entities;

public class ShopSettings : BaseEntity
{
    public string ServiceAreaLabel { get; set; } = "Hyderabad";
    public string ServedPincodesJson { get; set; } = "[]";
    public int LowStockThreshold { get; set; } = 5;
    public int OrderCancelWindowMinutes { get; set; } = 30;
    public string? ShopAddress { get; set; }
    public string? ShopPhone { get; set; }
    public string? TemplateOrderPacked { get; set; }
    public string? TemplateOrderShipped { get; set; }
    public string? TemplateOrderDelivered { get; set; }
}

public class ProcessedWhatsAppMessage : BaseEntity
{
    public string MessageId { get; set; } = string.Empty;
    public DateTime ProcessedAt { get; set; }
}
