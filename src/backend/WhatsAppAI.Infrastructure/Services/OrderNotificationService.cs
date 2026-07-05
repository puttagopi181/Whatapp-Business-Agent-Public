using Microsoft.Extensions.Logging;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Infrastructure.Services;

public class OrderNotificationService : IOrderNotificationService
{
    private readonly IWhatsAppService _whatsApp;
    private readonly IShopSettingsService _shopSettings;
    private readonly ILogger<OrderNotificationService> _logger;

    public OrderNotificationService(
        IWhatsAppService whatsApp,
        IShopSettingsService shopSettings,
        ILogger<OrderNotificationService> logger)
    {
        _whatsApp = whatsApp;
        _shopSettings = shopSettings;
        _logger = logger;
    }

    public async Task NotifyOrderConfirmedAsync(OrderDto order, CancellationToken cancellationToken = default)
    {
        await NotifyOrderPlacedAsync(order, cancellationToken);
    }

    public async Task<NotifyOrderPlacedResultDto> NotifyOrderPlacedAsync(
        OrderDto order,
        CancellationToken cancellationToken = default)
    {
        var phones = OrderNotifyHelper.ResolveNotifyPhones(order);
        var summary = OrderSummaryFormatter.FormatWhatsAppConfirmation(order);
        var sent = await SendToPhonesAsync(phones, summary, null, cancellationToken);

        return new NotifyOrderPlacedResultDto
        {
            NotificationAttempted = true,
            NotificationSent = sent,
            WhatsAppConfigured = _whatsApp.IsConfigured,
            NotifiedPhoneNumbers = sent ? OrderNotifyHelper.FormatPhoneList(phones) : null,
            Message = WhatsAppNotificationHelper.BuildResultMessage(
                _whatsApp.IsConfigured,
                sent,
                sent ? OrderNotifyHelper.FormatPhoneList(phones) : null)
        };
    }

    public async Task<OrderNotificationResult> NotifyStatusChangeAsync(
        OrderDto order,
        string previousStatus,
        OrderStatusNotificationContext? context = null,
        CancellationToken cancellationToken = default)
    {
        context ??= new OrderStatusNotificationContext();

        if (string.Equals(order.Status, previousStatus, StringComparison.OrdinalIgnoreCase)
            && !context.NotifyCustomer)
        {
            return new OrderNotificationResult();
        }

        if (string.Equals(order.Status, previousStatus, StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(context.Comment)
            && string.IsNullOrWhiteSpace(context.TrackingId)
            && string.IsNullOrWhiteSpace(order.TrackingId))
        {
            return new OrderNotificationResult();
        }

        if (!context.NotifyCustomer)
        {
            return new OrderNotificationResult();
        }

        var settings = await _shopSettings.GetAsync(cancellationToken);
        var shortId = order.Id.ToString()[..8].ToUpper();
        var trackingId = context.TrackingId ?? order.TrackingId;
        var message = BuildStatusMessage(order.Status, shortId, trackingId, context.Comment);

        if (message is null)
        {
            return new OrderNotificationResult();
        }

        var phones = OrderNotifyHelper.ResolveNotifyPhones(order);
        var templateName = order.Status switch
        {
            "Packed" => settings.TemplateOrderPacked,
            "Shipped" => settings.TemplateOrderShipped,
            "Delivered" => settings.TemplateOrderDelivered,
            _ => null
        };

        var templateParams = order.Status switch
        {
            "Shipped" => new[] { shortId, trackingId ?? order.ShippingPincode ?? "your area" },
            "Delivered" => new[] { shortId },
            _ => new[] { shortId }
        };

        var sent = await SendToPhonesAsync(phones, message, (templateName, templateParams), cancellationToken);
        var phoneList = sent ? OrderNotifyHelper.FormatPhoneList(phones) : null;

        return new OrderNotificationResult
        {
            NotificationAttempted = true,
            NotificationSent = sent,
            WhatsAppConfigured = _whatsApp.IsConfigured,
            NotifiedPhoneNumbers = phoneList,
            Message = WhatsAppNotificationHelper.BuildResultMessage(_whatsApp.IsConfigured, sent, phoneList)
        };
    }

    private static string? BuildStatusMessage(string status, string shortId, string? trackingId, string? comment)
    {
        var lines = status switch
        {
            "Confirmed" or "Pending" => new List<string> { $"Your order #{shortId} has been received and confirmed." },
            "Paid" => new List<string> { $"Payment received for order #{shortId}. We'll pack it soon." },
            "Packed" => new List<string> { $"Your order #{shortId} is packed and will ship soon." },
            "Shipped" => new List<string>
            {
                $"Your order #{shortId} has shipped!",
                !string.IsNullOrWhiteSpace(trackingId)
                    ? $"Tracking ID: {trackingId.Trim()}\nUse this ID with your courier to track the package."
                    : "We'll share tracking details as soon as they're available."
            },
            "Delivered" => new List<string> { $"Your order #{shortId} was delivered. Thank you for shopping with us!" },
            "Cancelled" => new List<string> { $"Your order #{shortId} has been cancelled." },
            _ => null
        };

        if (lines is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(comment))
        {
            lines.Add("");
            lines.Add($"Note: {comment.Trim()}");
        }

        return string.Join("\n", lines);
    }

    private async Task<bool> SendToPhonesAsync(
        IReadOnlyList<string> phones,
        string message,
        (string Name, string[] Parameters)? template,
        CancellationToken cancellationToken)
    {
        if (phones.Count == 0 || !_whatsApp.IsConfigured)
        {
            return false;
        }

        var anySent = false;

        foreach (var phone in phones)
        {
            try
            {
                if (template is not null && !string.IsNullOrWhiteSpace(template.Value.Name))
                {
                    var sent = await _whatsApp.SendTemplateAsync(
                        phone,
                        template.Value.Name,
                        template.Value.Parameters,
                        cancellationToken);
                    if (sent)
                    {
                        anySent = true;
                        continue;
                    }
                }

                if (await _whatsApp.SendMessageAsync(phone, message))
                {
                    anySent = true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send WhatsApp notification to {Phone}", phone);
            }
        }

        return anySent;
    }
}
