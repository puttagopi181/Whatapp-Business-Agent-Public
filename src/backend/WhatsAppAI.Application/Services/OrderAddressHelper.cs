namespace WhatsAppAI.Application.Services;

public static class OrderAddressHelper
{
    public static string? TryExtractDeliveryPhone(string? shippingAddress)
    {
        if (string.IsNullOrWhiteSpace(shippingAddress))
        {
            return null;
        }

        foreach (var line in shippingAddress.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!line.StartsWith("Phone:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var phonePart = line["Phone:".Length..].Trim();
            var normalized = DeliveryPhoneHelper.NormalizeWhatsAppNumber(phonePart);
            return DeliveryPhoneHelper.IsValid(normalized) ? normalized : null;
        }

        return null;
    }

    public static string ResolveDeliveryContactPhone(string? storedPhone, string? shippingAddress, string customerPhoneNumber)
    {
        if (!string.IsNullOrWhiteSpace(storedPhone))
        {
            var normalized = DeliveryPhoneHelper.NormalizeWhatsAppNumber(storedPhone);
            if (DeliveryPhoneHelper.IsValid(normalized))
            {
                return normalized;
            }
        }

        var extracted = TryExtractDeliveryPhone(shippingAddress);
        if (!string.IsNullOrWhiteSpace(extracted))
        {
            return extracted;
        }

        return DeliveryPhoneHelper.NormalizeWhatsAppNumber(customerPhoneNumber);
    }
}
