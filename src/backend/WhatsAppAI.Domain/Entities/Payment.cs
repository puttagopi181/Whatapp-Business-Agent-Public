namespace WhatsAppAI.Domain.Entities;

/// <summary>
/// Payment entity for payment tracking
/// </summary>
public class Payment : BaseEntity
{
    public Guid OrderId { get; set; }
    public decimal Amount { get; set; }
    public string PaymentMethod { get; set; } = "razorpay";
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public string? ExternalPaymentId { get; set; }
    public string? PaymentLink { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? FailureReason { get; set; }
    public Order? Order { get; set; }
}

public enum PaymentStatus
{
    Pending,
    Processing,
    Completed,
    Failed,
    Cancelled,
    Refunded
}
