using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Application.Services;

public static class ConversationFlowHelper
{
    public static bool IsMidFlow(ConversationSessionState session, IDeliveryService delivery) =>
        session.LastSearchResults.Count > 0
        || session.Cart.Count > 0
        || session.Delivery.HasAnyField
        || session.AwaitingPaymentMethod
        || CheckoutFlowHelper.IsCheckoutInProgress(session, delivery);
}
