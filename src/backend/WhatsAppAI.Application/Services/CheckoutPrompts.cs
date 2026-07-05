using WhatsAppAI.Application.Interfaces;

namespace WhatsAppAI.Application.Services;

public static class CheckoutPrompts
{
    public static string BuildDeliveryDetailsPrompt(IDeliveryService delivery)
    {
        var pincodes = string.Join(", ", delivery.GetServedPincodes());
        return
            "Before I place the order, please share delivery details:\n" +
            "1. Recipient name\n" +
            "2. Full address\n" +
            "3. City\n" +
            "4. 6-digit pincode\n" +
            "5. Contact phone (10-digit mobile)\n\n" +
            $"We deliver in {delivery.ServiceAreaLabel}: {pincodes}";
    }

    public static string BuildContactPhonePrompt(string whatsAppPhoneNumber)
    {
        var normalized = DeliveryPhoneHelper.NormalizeWhatsAppNumber(whatsAppPhoneNumber);
        var display = DeliveryPhoneHelper.IsValid(normalized)
            ? DeliveryPhoneHelper.FormatForDisplay(normalized)
            : "this WhatsApp number";

        return
            $"Almost done! Please share a contact phone for delivery (10-digit mobile), " +
            $"or reply *SAME* to use {display}.";
    }

    public static string BuildPaymentMethodPrompt(decimal cartTotal) =>
        $"Your order total is ₹{cartTotal:0}.\n\n" +
        "How would you like to pay?\n" +
        "• Reply *COD* or *Cash on delivery* to pay when your order arrives\n" +
        "• Reply *Pay online* for UPI / card (when available)\n\n" +
        "You can also tap a button below if shown.";

    public static string BuildOnlinePaymentUnavailablePrompt() =>
        "Online payment is not set up yet. Please reply *COD* or *Cash on delivery* to place your order.";

    public static string BuildUnrecognizedPaymentMethodPrompt() =>
        "Please choose a payment method:\n" +
        "• *COD* — pay cash when the order is delivered\n" +
        "• *Pay online* — UPI / card (when available)";
}
