namespace WhatsAppAI.Application.Services;

public static class PaymentMethodHelper
{
    public const string Cod = "cod";
    public const string Razorpay = "razorpay";

    public static string? NormalizeChoice(string? paymentMethod)
    {
        if (string.IsNullOrWhiteSpace(paymentMethod))
        {
            return null;
        }

        return paymentMethod.Trim().ToLowerInvariant() switch
        {
            Cod or "pay_cod" => Cod,
            Razorpay or "pay_online" => Razorpay,
            _ => null
        };
    }
}
