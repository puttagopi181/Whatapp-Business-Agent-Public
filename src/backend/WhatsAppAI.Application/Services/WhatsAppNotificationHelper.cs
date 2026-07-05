namespace WhatsAppAI.Application.Services;

public static class WhatsAppNotificationHelper
{
    public const string NotConfiguredMessage =
        "WhatsApp outbound is not configured on the API server. " +
        "Set WhatsApp__PhoneNumberId and WhatsApp__AccessToken in Render → Environment (local appsettings are not used when admin calls Render). " +
        "Your order change was still saved.";

    public const string SendFailedMessage =
        "Your order change was saved, but WhatsApp could not deliver the notification. " +
        "Notifications go to the customer's WhatsApp number from the order (not the delivery contact unless it differs). " +
        "On Render, verify WhatsApp__AccessToken and WhatsApp__PhoneNumberId are set and the customer has messaged your business number recently.";

    public static string BuildResultMessage(bool configured, bool sent, string? phoneList)
    {
        if (!configured)
        {
            return NotConfiguredMessage;
        }

        if (sent && !string.IsNullOrWhiteSpace(phoneList))
        {
            return $"WhatsApp notification sent to {phoneList}.";
        }

        return SendFailedMessage;
    }
}
