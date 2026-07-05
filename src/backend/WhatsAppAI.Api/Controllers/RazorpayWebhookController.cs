using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.Data;

namespace WhatsAppAI.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/webhooks/razorpay")]
public class RazorpayWebhookController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IPaymentService _payments;
    private readonly IOrderService _orders;
    private readonly IOrderNotificationService _notifications;
    private readonly ILogger<RazorpayWebhookController> _logger;

    public RazorpayWebhookController(
        ApplicationDbContext context,
        IPaymentService payments,
        IOrderService orders,
        IOrderNotificationService notifications,
        ILogger<RazorpayWebhookController> logger)
    {
        _context = context;
        _payments = payments;
        _orders = orders;
        _notifications = notifications;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> HandleWebhook(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body);
        var payload = await reader.ReadToEndAsync(cancellationToken);
        var signature = Request.Headers["X-Razorpay-Signature"].FirstOrDefault() ?? string.Empty;

        if (!_payments.IsConfigured)
        {
            return Ok(new { ignored = true, reason = "razorpay_not_configured" });
        }

        if (!await _payments.VerifyWebhookSignatureAsync(payload, signature))
        {
            _logger.LogWarning("Razorpay webhook signature verification failed");
            return Unauthorized();
        }

        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        var eventName = root.TryGetProperty("event", out var eventProp) ? eventProp.GetString() : null;

        if (eventName != "payment_link.paid" && eventName != "payment.captured")
        {
            return Ok(new { ignored = true, webhookEvent = eventName });
        }

        _logger.LogInformation("Processing Razorpay webhook event {Event}", eventName);

        var referenceId = TryGetReferenceId(root);
        var paymentLinkId = TryGetPaymentLinkId(root);
        var razorpayPaymentId = TryGetRazorpayPaymentId(root);

        var order = await FindOrderAsync(referenceId, paymentLinkId, cancellationToken);
        if (order is null)
        {
            _logger.LogWarning(
                "Razorpay webhook order not found. Reference={Reference}, PaymentLink={PaymentLink}, Event={Event}",
                referenceId,
                paymentLinkId,
                eventName);
            return Ok(new { ignored = true, reason = "order_not_found" });
        }

        if (order.Status == OrderStatus.Paid)
        {
            return Ok(new { already_paid = true, orderId = order.Id });
        }

        var previousStatus = order.Status.ToString();
        var now = DateTime.UtcNow;
        order.Status = OrderStatus.Paid;
        order.PaidAt = now;
        order.ConfirmedAt ??= now;
        order.UpdatedAt = now;

        var payment = await _context.Payments
            .Where(p => p.OrderId == order.Id)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (payment is not null)
        {
            payment.Status = PaymentStatus.Completed;
            payment.PaidAt = now;
            payment.UpdatedAt = now;
            if (!string.IsNullOrWhiteSpace(razorpayPaymentId))
            {
                payment.ExternalPaymentId = razorpayPaymentId;
            }
        }

        _context.OrderStatusUpdates.Add(new OrderStatusUpdate
        {
            Id = Guid.NewGuid(),
            TenantId = order.TenantId,
            OrderId = order.Id,
            PreviousStatus = previousStatus,
            NewStatus = OrderStatus.Paid.ToString(),
            Comment = "Payment received via Razorpay",
            CreatedAt = now,
            UpdatedAt = now
        });

        await _context.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Marked order {OrderId} as paid via Razorpay webhook ({Event})", order.Id, eventName);

        var dto = await _orders.GetByIdAsync(order.Id, cancellationToken);
        if (dto is not null)
        {
            await _notifications.NotifyStatusChangeAsync(
                dto,
                previousStatus,
                new OrderStatusNotificationContext { NotifyCustomer = true },
                cancellationToken);
        }

        return Ok(new { success = true, orderId = order.Id });
    }

    private async Task<Order?> FindOrderAsync(
        string? referenceId,
        string? paymentLinkId,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(referenceId) && TryParseOrderReference(referenceId, out var orderId))
        {
            var byReference = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
            if (byReference is not null)
            {
                return byReference;
            }
        }

        if (!string.IsNullOrWhiteSpace(paymentLinkId))
        {
            return await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.PaymentId == paymentLinkId, cancellationToken);
        }

        return null;
    }

    private static string? TryGetReferenceId(JsonElement root)
    {
        if (!root.TryGetProperty("payload", out var payloadRoot))
        {
            return null;
        }

        if (payloadRoot.TryGetProperty("payment_link", out var linkRoot)
            && linkRoot.TryGetProperty("entity", out var linkEntity)
            && linkEntity.TryGetProperty("reference_id", out var linkRef))
        {
            var reference = linkRef.GetString();
            if (!string.IsNullOrWhiteSpace(reference))
            {
                return reference;
            }
        }

        if (payloadRoot.TryGetProperty("payment", out var paymentRoot)
            && paymentRoot.TryGetProperty("entity", out var paymentEntity)
            && paymentEntity.TryGetProperty("reference_id", out var paymentRef))
        {
            return paymentRef.GetString();
        }

        return null;
    }

    private static string? TryGetPaymentLinkId(JsonElement root)
    {
        if (!root.TryGetProperty("payload", out var payloadRoot))
        {
            return null;
        }

        if (payloadRoot.TryGetProperty("payment_link", out var linkRoot)
            && linkRoot.TryGetProperty("entity", out var linkEntity)
            && linkEntity.TryGetProperty("id", out var linkId))
        {
            return linkId.GetString();
        }

        if (payloadRoot.TryGetProperty("payment", out var paymentRoot)
            && paymentRoot.TryGetProperty("entity", out var paymentEntity))
        {
            if (paymentEntity.TryGetProperty("payment_link_id", out var paymentLinkIdProp))
            {
                return paymentLinkIdProp.GetString();
            }

            if (paymentEntity.TryGetProperty("notes", out var notes)
                && notes.ValueKind == JsonValueKind.Object
                && notes.TryGetProperty("payment_link_id", out var noteLinkId))
            {
                return noteLinkId.GetString();
            }
        }

        return null;
    }

    private static string? TryGetRazorpayPaymentId(JsonElement root)
    {
        if (root.TryGetProperty("payload", out var payloadRoot)
            && payloadRoot.TryGetProperty("payment", out var paymentRoot)
            && paymentRoot.TryGetProperty("entity", out var paymentEntity)
            && paymentEntity.TryGetProperty("id", out var idProp))
        {
            return idProp.GetString();
        }

        return null;
    }

    private static bool TryParseOrderReference(string referenceId, out Guid orderId)
    {
        if (Guid.TryParse(referenceId, out orderId))
        {
            return true;
        }

        return referenceId.Length == 32
            && Guid.TryParseExact(referenceId, "N", out orderId);
    }
}
