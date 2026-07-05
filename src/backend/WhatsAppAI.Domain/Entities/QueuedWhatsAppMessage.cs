namespace WhatsAppAI.Domain.Entities;

public enum WhatsAppMessageQueueStatus
{
    Pending = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3
}

/// <summary>
/// Durable queue for inbound WhatsApp messages — webhook enqueues and returns 200 immediately.
/// </summary>
public class QueuedWhatsAppMessage : BaseEntity
{
    public string CustomerPhoneNumber { get; set; } = string.Empty;
    public string MessageText { get; set; } = string.Empty;
    public string? WhatsAppMessageId { get; set; }
    public WhatsAppMessageQueueStatus Status { get; set; } = WhatsAppMessageQueueStatus.Pending;
    public int AttemptCount { get; set; }
    public string? LastError { get; set; }
    public DateTime? ProcessingStartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}
