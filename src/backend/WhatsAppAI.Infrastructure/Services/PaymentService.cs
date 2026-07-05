using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Infrastructure.Services;

/// <summary>
/// Razorpay payment link integration (scaffold — enable with real KeyId/KeySecret).
/// </summary>
public class PaymentService : IPaymentService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<PaymentService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public bool IsConfigured
    {
        get
        {
            var keyId = _configuration["Razorpay:KeyId"];
            var keySecret = _configuration["Razorpay:KeySecret"];
            return IsRealCredential(keyId) && IsRealCredential(keySecret);
        }
    }

    public async Task<PaymentLinkResult> CreatePaymentLinkAsync(
        Guid orderId,
        decimal amount,
        string customerPhone,
        string description,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            return PaymentLinkResult.Failed("Razorpay is not configured.");
        }

        var keyId = _configuration["Razorpay:KeyId"]!.Trim();
        var keySecret = _configuration["Razorpay:KeySecret"]!.Trim();
        var amountPaise = (int)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);
        if (amountPaise <= 0)
        {
            return PaymentLinkResult.Failed("Order amount must be greater than zero.");
        }

        var phone = NormalizePhone(customerPhone);
        var payload = new
        {
            amount = amountPaise,
            currency = "INR",
            accept_partial = false,
            description,
            reference_id = orderId.ToString("N"),
            customer = new { contact = phone },
            notify = new { sms = false, email = false },
            reminder_enable = false
        };

        try
        {
            var client = _httpClientFactory.CreateClient(nameof(PaymentService));
            var auth = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{keyId}:{keySecret}"));
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.razorpay.com/v1/payment_links");
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", auth);
            request.Content = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json");

            using var response = await client.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Razorpay payment link failed for order {OrderId}: {Status} {Body}",
                    orderId,
                    response.StatusCode,
                    body);
                return PaymentLinkResult.Failed("Could not create payment link. Please try COD or contact the shop.");
            }

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var link = root.TryGetProperty("short_url", out var shortUrlProp)
                ? shortUrlProp.GetString()
                : null;
            var externalId = root.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;

            if (string.IsNullOrWhiteSpace(link))
            {
                _logger.LogWarning("Razorpay response missing short_url for order {OrderId}: {Body}", orderId, body);
                return PaymentLinkResult.Failed("Payment link was created but could not be read. Please try COD.");
            }

            _logger.LogInformation("Created Razorpay payment link for order {OrderId}", orderId);
            return PaymentLinkResult.Succeeded(link, externalId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Razorpay payment link error for order {OrderId}", orderId);
            return PaymentLinkResult.Failed("Online payment is temporarily unavailable. Please choose COD.");
        }
    }

    public Task<bool> VerifyWebhookSignatureAsync(string payload, string signature)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(signature))
        {
            return Task.FromResult(false);
        }

        var webhookSecret = _configuration["Razorpay:WebhookSecret"]?.Trim();
        var secret = IsRealCredential(webhookSecret)
            ? webhookSecret
            : _configuration["Razorpay:KeySecret"]?.Trim();
        if (string.IsNullOrWhiteSpace(secret))
        {
            return Task.FromResult(false);
        }

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        var expected = Convert.ToHexString(hash).ToLowerInvariant();
        var provided = signature.Trim().ToLowerInvariant();
        return Task.FromResult(CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(provided)));
    }

    private static bool IsRealCredential(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        return !trimmed.StartsWith("your-", StringComparison.OrdinalIgnoreCase)
            && !trimmed.Contains("your_key", StringComparison.OrdinalIgnoreCase)
            && !trimmed.Equals("not-set", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizePhone(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length >= 10)
        {
            return digits[^10..];
        }

        return digits;
    }
}
