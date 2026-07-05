using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Application.Services;

/// <summary>
/// WhatsApp interactive button ids and labels. Ids are mapped to agent text in WhatsAppWebhookController.
/// </summary>
public static class WhatsAppQuickActionButtons
{
    public const string StartOverId = "start_over";
    public const string CartId = "cart";
    public const string CheckoutId = "checkout";

    public const string ActionsBody = "What would you like to do next?";
    public const string CheckoutBody = "Continue checkout or start fresh?";

    public static IReadOnlyList<(string Id, string Title)> Actions { get; } =
    [
        (CartId, "View cart"),
        (StartOverId, "Start over")
    ];

    public static (string Body, IReadOnlyList<(string Id, string Title)> Buttons) ForSession(
        ConversationSessionState session,
        IDeliveryService delivery)
    {
        if (CheckoutFlowHelper.IsCheckoutInProgress(session, delivery))
        {
            return (CheckoutBody,
            [
                (CheckoutId, "Continue checkout"),
                (StartOverId, "Start over")
            ]);
        }

        if (session.Cart.Count > 0)
        {
            return (ActionsBody,
            [
                (CartId, "View cart"),
                (CheckoutId, "Checkout"),
                (StartOverId, "Start over")
            ]);
        }

        return (ActionsBody, [(StartOverId, "Start over")]);
    }

    public static string FormatTranscriptLabel(string body, IReadOnlyList<(string Id, string Title)> buttons) =>
        $"{body} [{string.Join(" | ", buttons.Select(b => b.Title))}]";
}
