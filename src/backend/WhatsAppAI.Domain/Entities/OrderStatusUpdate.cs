namespace WhatsAppAI.Domain.Entities;

/// <summary>
/// Audit trail for admin order status changes and customer notifications.
/// </summary>
public class OrderStatusUpdate : BaseEntity
{
    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public string PreviousStatus { get; set; } = string.Empty;
    public string NewStatus { get; set; } = string.Empty;
    public string? Comment { get; set; }
    public string? TrackingId { get; set; }
    public bool NotificationSent { get; set; }
    public string? NotifiedPhoneNumbers { get; set; }
}
