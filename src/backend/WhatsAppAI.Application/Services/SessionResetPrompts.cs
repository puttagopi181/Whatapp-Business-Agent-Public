namespace WhatsAppAI.Application.Services;

public static class SessionResetPrompts
{
    public const string ReplyHint =
        "Tip: say *start over* anytime to reset the conversation and begin fresh.";

    public const string OrderConfirmationFooter =
        "We'll notify you when your order is packed and shipped. Reply *cart* to shop more, or *start over* to reset the conversation.";

    public const string PaymentPendingFooter =
        "Once paid, we'll pack and ship your order. Reply *cart* to shop more, or *start over* to reset the conversation.";
}
