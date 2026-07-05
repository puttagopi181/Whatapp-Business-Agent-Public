namespace WhatsAppAI.Application.DTOs;

public class CreateOrderDto
{
    public string CustomerPhoneNumber { get; set; } = string.Empty;
    public List<OrderItemDto> Items { get; set; } = new();
    public string? ShippingAddress { get; set; }
}

public class OrderItemDto
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TotalPrice { get; set; }
    public string? PersonalizationNotes { get; set; }
}

public class OrderDto
{
    public Guid Id { get; set; }
    public string CustomerPhoneNumber { get; set; } = string.Empty;
    public string? RecipientName { get; set; }
    public string? DeliveryContactPhone { get; set; }
    public string Status { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public List<OrderItemDto> Items { get; set; } = new();
    public string? PaymentId { get; set; }
    public string? PaymentMethod { get; set; }
    public string? PaymentLink { get; set; }
    public string? ShippingAddress { get; set; }
    public string? ShippingPincode { get; set; }
    public string? TrackingId { get; set; }
    public Guid? ConversationId { get; set; }
    public string? ExpectedDeliveryDate { get; set; }
    public string? DeliverySlot { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public List<OrderStatusUpdateDto> StatusUpdates { get; set; } = new();
}

public class OrderStatusUpdateDto
{
    public Guid Id { get; set; }
    public string PreviousStatus { get; set; } = string.Empty;
    public string NewStatus { get; set; } = string.Empty;
    public string? Comment { get; set; }
    public string? TrackingId { get; set; }
    public bool NotificationSent { get; set; }
    public string? NotifiedPhoneNumbers { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class UpdateOrderStatusDto
{
    public string Status { get; set; } = string.Empty;
    public string? TrackingId { get; set; }
    public string? Comment { get; set; }
    public bool NotifyCustomer { get; set; } = true;
}

public class NotifyOrderPlacedResultDto
{
    public bool NotificationAttempted { get; set; }
    public bool NotificationSent { get; set; }
    public bool WhatsAppConfigured { get; set; }
    public string? NotifiedPhoneNumbers { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class OrderStatusUpdateResponseDto
{
    public OrderDto Order { get; set; } = null!;
    public bool NotificationAttempted { get; set; }
    public bool NotificationSent { get; set; }
    public bool WhatsAppConfigured { get; set; }
    public string? NotificationMessage { get; set; }
}

public class OrderTestingToolsDto
{
    public bool ClearAllOrdersEnabled { get; set; }
    public bool WhatsAppConfigured { get; set; }
    public string WhatsAppStatusHint { get; set; } = string.Empty;
}

public class ClearAllTestingOrdersResultDto
{
    public int OrdersDeleted { get; set; }
    public int StockUnitsRestored { get; set; }
    public string Message { get; set; } = string.Empty;
}
