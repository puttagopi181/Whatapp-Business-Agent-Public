using System.Text.RegularExpressions;

namespace WhatsAppAI.Application.Services;

public static class DeliveryPhoneHelper
{
    private static readonly Regex IndianMobileRegex = new(@"(?<!\d)(?:\+?91[\s-]?)?([6-9]\d{9})(?!\d)", RegexOptions.Compiled);

    public static bool IsSameAsWhatsAppRequest(string message) =>
        string.Equals(message?.Trim(), "SAME", StringComparison.OrdinalIgnoreCase);

    public static bool TryParse(string message, out string normalizedPhone)
    {
        normalizedPhone = string.Empty;
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        var match = IndianMobileRegex.Match(message);
        if (!match.Success)
        {
            return false;
        }

        normalizedPhone = match.Groups[1].Value;
        return normalizedPhone.Length == 10;
    }

    public static string NormalizeWhatsAppNumber(string whatsAppPhone)
    {
        var digits = new string(whatsAppPhone.Where(char.IsDigit).ToArray());
        if (digits.Length == 12 && digits.StartsWith("91", StringComparison.Ordinal))
        {
            return digits[2..];
        }

        if (digits.Length == 10)
        {
            return digits;
        }

        return digits.Length > 10 ? digits[^10..] : digits;
    }

    public static bool IsValid(string phone) =>
        phone.Length == 10 && phone[0] is >= '6' and <= '9';

    public static string FormatForDisplay(string phone) =>
        phone.Length == 10 ? $"+91 {phone[..5]} {phone[5..]}" : phone;
}
