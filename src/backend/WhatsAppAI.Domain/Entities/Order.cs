namespace WhatsAppAI.Domain.Entities;

/// <summary>
/// Order entity for order management
/// </summary>
public class Order : BaseEntity
{
    public string CustomerPhoneNumber { get; set; } = string.Empty;
    /// <summary>Recipient name from checkout delivery details.</summary>
    public string? RecipientName { get; set; }
    /// <summary>10-digit delivery contact mobile from checkout (may differ from WhatsApp customer).</summary>
    public string? DeliveryContactPhone { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public decimal TotalAmount { get; set; }
    public List<OrderItem> Items { get; set; } = new();
    public string? PaymentId { get; set; }
    public string? ShippingAddress { get; set; }
    public string? ShippingPincode { get; set; }
    public string? TrackingId { get; set; }
    public Guid? ConversationId { get; set; }
    public DateOnly? ExpectedDeliveryDate { get; set; }
    public string? DeliverySlot { get; set; }
    public List<OrderStatusUpdate> StatusUpdates { get; set; } = new();
    public DateTime? ConfirmedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
}

public enum OrderStatus
{
    Pending,
    Confirmed,
    Paid,
    Packed,
    Shipped,
    Delivered,
    Cancelled
}
