namespace WhatsAppAI.Domain.Interfaces;

public class PaymentLinkResult
{
    public bool Success { get; init; }
    public string? PaymentLink { get; init; }
    public string? ExternalPaymentId { get; init; }
    public string? ErrorMessage { get; init; }

    public static PaymentLinkResult Succeeded(string link, string? externalId = null) =>
        new() { Success = true, PaymentLink = link, ExternalPaymentId = externalId };

    public static PaymentLinkResult Failed(string message) =>
        new() { Success = false, ErrorMessage = message };
}

/// <summary>
/// Interface for payment service integration
/// </summary>
public interface IPaymentService
{
    bool IsConfigured { get; }

    Task<PaymentLinkResult> CreatePaymentLinkAsync(
        Guid orderId,
        decimal amount,
        string customerPhone,
        string description,
        CancellationToken cancellationToken = default);

    Task<bool> VerifyWebhookSignatureAsync(string payload, string signature);
}
