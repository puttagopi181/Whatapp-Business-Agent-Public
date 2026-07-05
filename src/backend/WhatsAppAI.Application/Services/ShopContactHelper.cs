using WhatsAppAI.Application.DTOs;

namespace WhatsAppAI.Application.Services;

public static class ShopContactHelper
{
    public static string? FormatContactFooter(ShopSettingsDto settings)
    {
        var address = settings.ShopAddress?.Trim();
        var phone = NormalizePhone(settings.ShopPhone);

        if (string.IsNullOrWhiteSpace(address) && string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var lines = new List<string> { "Questions? Reach us at:" };

        if (!string.IsNullOrWhiteSpace(phone))
        {
            lines.Add($"Phone: {DeliveryPhoneHelper.FormatForDisplay(phone)}");
        }

        if (!string.IsNullOrWhiteSpace(address))
        {
            lines.Add(address);
        }

        return string.Join("\n", lines);
    }

    public static void AppendContactFooterIfMissing(List<string> messages, ShopSettingsDto settings)
    {
        if (messages.Count == 0)
        {
            return;
        }

        var footer = FormatContactFooter(settings);
        if (string.IsNullOrWhiteSpace(footer))
        {
            return;
        }

        var lastIndex = messages.Count - 1;
        if (messages[lastIndex].Contains("Questions? Reach us at:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        messages[lastIndex] = $"{messages[lastIndex].TrimEnd()}\n\n{footer}";
    }

    private static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return string.Empty;
        }

        var normalized = DeliveryPhoneHelper.NormalizeWhatsAppNumber(phone);
        return DeliveryPhoneHelper.IsValid(normalized) ? normalized : phone.Trim();
    }
}
