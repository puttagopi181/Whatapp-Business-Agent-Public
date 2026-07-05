namespace WhatsAppAI.Application.DTOs;

/// <summary>
/// DTO for WhatsApp webhook payloads
/// </summary>
public class WhatsAppWebhookDto
{
    public string? Hub_Challenge { get; set; }
    public string? Hub_Verify_Token { get; set; }
    public string? Hub_Mode { get; set; }
    public WhatsAppMessageDto? Entry { get; set; }
}

public class WhatsAppMessageDto
{
    public string? PhoneNumber { get; set; }
    public string? Message { get; set; }
    public string? MessageType { get; set; }
    public DateTime Timestamp { get; set; }
}
