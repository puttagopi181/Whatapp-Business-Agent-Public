using System.Text.RegularExpressions;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Application.Services;

public static class CheckoutFlowHelper
{
    public static bool IsCheckoutInProgress(ConversationSessionState session, IDeliveryService delivery) =>
        session.Cart.Count > 0
        && (!delivery.IsAddressReadyForOrder(session.Delivery) || session.AwaitingPaymentMethod);

    public static bool IsAwaitingPaymentMethod(ConversationSessionState session, IDeliveryService delivery) =>
        session.Cart.Count > 0
        && delivery.IsAddressReadyForOrder(session.Delivery)
        && session.AwaitingPaymentMethod;

    public static bool IsReadyToPlaceOrder(ConversationSessionState session, IDeliveryService delivery) =>
        session.Cart.Count > 0
        && delivery.IsAddressReadyForOrder(session.Delivery)
        && !session.AwaitingPaymentMethod;

    public static bool HasDeliveryAddressFields(DeliveryAddressState delivery, IDeliveryService deliveryService)
    {
        if (string.IsNullOrWhiteSpace(delivery.RecipientName)
            || string.IsNullOrWhiteSpace(delivery.AddressLine)
            || string.IsNullOrWhiteSpace(delivery.City)
            || string.IsNullOrWhiteSpace(delivery.Pincode))
        {
            return false;
        }

        var check = deliveryService.CheckPincode(delivery.Pincode);
        return check.IsValidFormat && check.IsServed;
    }

    public static bool IsAwaitingContactPhone(ConversationSessionState session, IDeliveryService delivery) =>
        session.Cart.Count > 0
        && HasDeliveryAddressFields(session.Delivery, delivery)
        && string.IsNullOrWhiteSpace(session.Delivery.ContactPhone);

    public static bool TryExtractPincode(string message, out string pincode)
    {
        pincode = string.Empty;
        var match = Regex.Match(message, @"\b(\d{6})\b");
        if (!match.Success)
        {
            return false;
        }

        pincode = match.Groups[1].Value;
        return true;
    }
}
