namespace WhatsAppAI.Domain.Entities;

/// <summary>
/// Order item entity for individual items in an order
/// </summary>
public class OrderItem : BaseEntity
{
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TotalPrice { get; set; }
    public string? PersonalizationNotes { get; set; }
    public Product? Product { get; set; }
    public Order? Order { get; set; }
}
