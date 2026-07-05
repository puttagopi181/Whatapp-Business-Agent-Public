namespace WhatsAppAI.Application.Services;

public static class SessionResetPrompts
{
    public const string ReplyHint =
        "Tip: tap *Start over* below or type *start over* anytime to begin fresh.";

    public const string OrderConfirmationFooter =
        "We'll notify you when your order is packed and shipped. Reply *cart* to shop more, or *start over* to reset the conversation.";

    public const string PaymentPendingFooter =
        "Once paid, we'll pack and ship your order. Reply *cart* to shop more, or *start over* to reset the conversation.";
}
