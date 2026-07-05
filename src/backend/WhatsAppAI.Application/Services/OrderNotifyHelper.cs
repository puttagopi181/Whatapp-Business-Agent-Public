using WhatsAppAI.Application.DTOs;

namespace WhatsAppAI.Application.Services;

public static class OrderNotifyHelper
{
    /// <summary>
    /// WhatsApp customer first (they chat with the bot); delivery contact second when different.
    /// </summary>
    public static IReadOnlyList<string> ResolveNotifyPhones(OrderDto order)
    {
        var customer = Normalize(order.CustomerPhoneNumber);
        var delivery = Normalize(order.DeliveryContactPhone);
        var phones = new List<string>();

        if (!string.IsNullOrEmpty(customer))
        {
            phones.Add(customer);
        }

        if (!string.IsNullOrEmpty(delivery) && delivery != customer)
        {
            phones.Add(delivery);
        }

        return phones;
    }

    public static string FormatPhoneList(IReadOnlyList<string> phones) =>
        string.Join(", ", phones.Select(DeliveryPhoneHelper.FormatForDisplay));

    private static string Normalize(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return string.Empty;
        }

        var normalized = DeliveryPhoneHelper.NormalizeWhatsAppNumber(phone);
        return DeliveryPhoneHelper.IsValid(normalized) ? normalized : string.Empty;
    }
}
