using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.WhatsApp;

namespace WhatsAppAI.Api.Controllers;

[ApiController]
[Route("api/webhooks/whatsapp")]
public class WhatsAppWebhookController : ControllerBase
{
    private readonly IMessageOrchestrator _messageOrchestrator;
    private readonly IWhatsAppMessageQueueService _messageQueue;
    private readonly IWhatsAppService _whatsAppService;
    private readonly IWebhookDedupService _webhookDedup;
    private readonly MetaWhatsAppClient _metaClient;
    private readonly WhatsAppOptions _options;
    private readonly ILogger<WhatsAppWebhookController> _logger;

    private const string LlmUnavailableMessage =
        "We're having trouble connecting to our AI assistant right now. Please try again in a moment.";

    public WhatsAppWebhookController(
        IMessageOrchestrator messageOrchestrator,
        IWhatsAppMessageQueueService messageQueue,
        IWhatsAppService whatsAppService,
        IWebhookDedupService webhookDedup,
        MetaWhatsAppClient metaClient,
        WhatsAppOptions options,
        ILogger<WhatsAppWebhookController> logger)
    {
        _messageOrchestrator = messageOrchestrator;
        _messageQueue = messageQueue;
        _whatsAppService = whatsAppService;
        _webhookDedup = webhookDedup;
        _metaClient = metaClient;
        _options = options;
        _logger = logger;
    }

    [HttpGet]
    public IActionResult VerifyWebhook(
        [FromQuery(Name = "hub.mode")] string? mode,
        [FromQuery(Name = "hub.verify_token")] string? token,
        [FromQuery(Name = "hub.challenge")] string? challenge)
    {
        _logger.LogInformation("WhatsApp webhook verification request received");

        if (mode == "subscribe" && !string.IsNullOrWhiteSpace(challenge))
        {
            var isValid = _whatsAppService.ValidateWebhookAsync(token ?? string.Empty, challenge).GetAwaiter().GetResult();
            if (isValid)
            {
                return Content(challenge, "text/plain");
            }
        }

        return Unauthorized();
    }

    [HttpPost]
    public async Task<IActionResult> ReceiveWebhook(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var rawBody = await reader.ReadToEndAsync(cancellationToken);

        _logger.LogInformation("WhatsApp webhook POST received ({Length} bytes)", rawBody.Length);

        if (ShouldValidateWebhookSignature(_options.AppSecret))
        {
            var signature = Request.Headers["X-Hub-Signature-256"].FirstOrDefault();
            if (!_metaClient.ValidateSignature(signature, rawBody))
            {
                _logger.LogWarning("Invalid WhatsApp webhook signature");
                return Unauthorized();
            }
        }

        MetaWebhookPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<MetaWebhookPayload>(rawBody);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Invalid WhatsApp webhook JSON");
            return Ok();
        }

        if (payload?.Object != "whatsapp_business_account")
        {
            _logger.LogInformation("Webhook ignored: object type was {ObjectType}", payload?.Object ?? "null");
            return Ok();
        }

        foreach (var entry in payload.Entry)
        {
            foreach (var change in entry.Changes)
            {
                var messages = change.Value?.Messages ?? [];
                if (messages.Count == 0)
                {
                    _logger.LogInformation("Webhook field {Field} had no messages (likely status update)", change.Field);
                    continue;
                }

                foreach (var message in messages)
                {
                    var text = ExtractIncomingMessageText(message);
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        _logger.LogInformation("Skipping unsupported message type {Type}", message.Type);
                        continue;
                    }

                    var phone = message.From ?? string.Empty;
                    var messageId = message.Id;

                    _logger.LogInformation("Incoming WhatsApp message from {Phone}: {Text}", phone, text);

                    if (_options.ProcessMessagesAsync)
                    {
                        var enqueued = await _messageQueue.TryEnqueueAsync(phone, text, messageId, cancellationToken);
                        if (!enqueued)
                        {
                            _logger.LogInformation("Message not enqueued (duplicate or queue error) {MessageId}", messageId);
                        }

                        continue;
                    }

                    await ProcessSynchronouslyAsync(phone, text, messageId, cancellationToken);
                }
            }
        }

        return Ok();
    }

    private async Task ProcessSynchronouslyAsync(
        string phone,
        string text,
        string? messageId,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(messageId))
        {
            if (!await _webhookDedup.TryMarkProcessedAsync(messageId, cancellationToken))
            {
                _logger.LogInformation("Skipping duplicate WhatsApp message {MessageId}", messageId);
                return;
            }
        }

        try
        {
            await _messageOrchestrator.ProcessIncomingMessageAsync(
                phone, text, sendWhatsAppResponses: true, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to process WhatsApp message from {Phone}: {Error}",
                phone,
                ex.InnerException?.Message ?? ex.Message);

            await TrySendUnavailableAsync(phone);
        }
    }

    private async Task TrySendUnavailableAsync(string phone)
    {
        try
        {
            if (_options.IsConfigured)
            {
                await _whatsAppService.SendMessageAsync(phone, LlmUnavailableMessage);
            }
        }
        catch (Exception sendEx)
        {
            _logger.LogError(sendEx, "Failed to send error reply to {Phone}", phone);
        }
    }

    private static bool ShouldValidateWebhookSignature(string? appSecret) =>
        !string.IsNullOrWhiteSpace(appSecret)
        && !appSecret.StartsWith("your-", StringComparison.OrdinalIgnoreCase)
        && !appSecret.Equals("not-set", StringComparison.OrdinalIgnoreCase)
        && !appSecret.Equals("YOUR_META_APP_SECRET", StringComparison.OrdinalIgnoreCase);

    private static string? ExtractIncomingMessageText(MetaIncomingMessage message)
    {
        if (message.Type == "text")
        {
            return message.Text?.Body;
        }

        if (message.Type == "interactive" && message.Interactive?.ButtonReply is { } button)
        {
            return button.Id switch
            {
                "browse" => "show all products",
                "cart" => "show cart",
                "checkout" => "checkout",
                "confirm" => "confirm order",
                "pay_cod" => "cash on delivery",
                "pay_online" => "pay online",
                "start_over" => "start over",
                var id when id.StartsWith("add_", StringComparison.Ordinal) => $"add item {id["add_".Length..]}",
                _ => button.Title
            };
        }

        if (message.Type == "interactive" && message.Interactive?.ListReply is { } listReply)
        {
            return listReply.Id switch
            {
                var id when id.StartsWith("add_", StringComparison.Ordinal) => $"add item {id["add_".Length..]}",
                _ => listReply.Title
            };
        }

        return null;
    }
}
