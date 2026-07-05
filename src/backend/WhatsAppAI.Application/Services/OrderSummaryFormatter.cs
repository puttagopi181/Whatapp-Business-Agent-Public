using WhatsAppAI.Application.DTOs;

namespace WhatsAppAI.Application.Services;

public static class OrderSummaryFormatter
{
    public static string FormatWhatsAppConfirmation(OrderDto order)
    {
        var shortId = order.Id.ToString()[..8].ToUpper();
        var isCod = string.Equals(order.PaymentMethod, PaymentMethodHelper.Cod, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(order.PaymentMethod);
        var lines = new List<string>
        {
            $"Order #{shortId} confirmed!",
            $"Total: ₹{order.TotalAmount:0}",
            isCod
                ? "Payment: Cash on delivery — pay when your order arrives."
                : $"Payment: {FormatPaymentMethodLabel(order.PaymentMethod)}",
            $"Status: {order.Status}"
        };

        if (!string.IsNullOrWhiteSpace(order.ShippingAddress))
        {
            lines.Add($"Delivery:\n{order.ShippingAddress}");
        }

        if (!string.IsNullOrWhiteSpace(order.ShippingPincode))
        {
            lines.Add($"Pincode: {order.ShippingPincode}");
        }

        if (!string.IsNullOrWhiteSpace(order.ExpectedDeliveryDate))
        {
            lines.Add($"Expected: {order.ExpectedDeliveryDate}" +
                (string.IsNullOrWhiteSpace(order.DeliverySlot) ? "" : $" ({order.DeliverySlot})"));
        }

        if (order.Items.Count > 0)
        {
            lines.Add("");
            lines.Add("Items:");
            foreach (var item in order.Items)
            {
                var line = $"• {item.ProductName} x{item.Quantity} — ₹{item.TotalPrice:0}";
                if (!string.IsNullOrWhiteSpace(item.PersonalizationNotes))
                {
                    line += $"\n  Note: {item.PersonalizationNotes}";
                }

                lines.Add(line);
            }
        }

        lines.Add("");
        lines.Add(SessionResetPrompts.OrderConfirmationFooter);

        return string.Join("\n", lines);
    }

    public static string FormatWhatsAppPaymentPending(OrderDto order)
    {
        var shortId = order.Id.ToString()[..8].ToUpper();
        var lines = new List<string>
        {
            $"Order #{shortId} is ready — complete payment to confirm.",
            $"Total: ₹{order.TotalAmount:0}",
            "",
            "Pay securely here:",
            order.PaymentLink ?? "(payment link unavailable)",
            "",
            SessionResetPrompts.PaymentPendingFooter
        };

        return string.Join("\n", lines);
    }

    private static string FormatPaymentMethodLabel(string? paymentMethod) =>
        paymentMethod?.ToLowerInvariant() switch
        {
            PaymentMethodHelper.Cod => "Cash on delivery",
            PaymentMethodHelper.Razorpay => "Online (Razorpay)",
            _ => paymentMethod ?? "—"
        };

    public static string FormatInvoiceHtml(OrderDto order)
    {
        var shortId = order.Id.ToString()[..8].ToUpper();
        var itemRows = string.Join("", order.Items.Select(i =>
            $"<tr><td>{Escape(i.ProductName)}</td><td>{i.Quantity}</td><td>₹{i.UnitPrice:0}</td><td>₹{i.TotalPrice:0}</td></tr>"));

        return "<!DOCTYPE html><html><head><meta charset=\"utf-8\"/><title>Order #" + shortId + "</title>" +
            "<style>" +
            "body{font-family:Arial,sans-serif;max-width:640px;margin:2rem auto;color:#222;}" +
            "h1{font-size:1.25rem;}" +
            "table{width:100%;border-collapse:collapse;margin-top:1rem;}" +
            "th,td{border:1px solid #ddd;padding:8px;text-align:left;}" +
            "th{background:#f5f5f5;}" +
            ".total{font-weight:bold;margin-top:1rem;}" +
            "</style></head><body>" +
            "<h1>Gift Shop — Order #" + shortId + "</h1>" +
            "<p>Date: " + order.CreatedAt.ToString("dd MMM yyyy HH:mm") + " UTC<br/>" +
            "WhatsApp customer: " + Escape(order.CustomerPhoneNumber) + "<br/>" +
            "Delivery contact: " + Escape(order.DeliveryContactPhone ?? "—") + "<br/>" +
            "Recipient: " + Escape(order.RecipientName ?? "—") + "<br/>" +
            "Status: " + Escape(order.Status) +
            (string.IsNullOrWhiteSpace(order.TrackingId) ? "" : "<br/>Tracking: " + Escape(order.TrackingId)) + "</p>" +
            "<p><strong>Deliver to:</strong><br/>" + Escape(order.ShippingAddress ?? "—") + "<br/>" +
            "Pincode: " + Escape(order.ShippingPincode ?? "—") + "</p>" +
            "<table><tr><th>Item</th><th>Qty</th><th>Unit</th><th>Total</th></tr>" +
            itemRows +
            "</table><p class=\"total\">Grand total: ₹" + order.TotalAmount.ToString("0") + "</p>" +
            "</body></html>";
    }

    private static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
