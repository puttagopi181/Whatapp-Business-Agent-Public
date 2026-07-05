using WhatsAppAI.Domain.Entities;

namespace WhatsAppAI.Application.Services;

/// <summary>
/// How product discounts are represented and explained to customers.
/// </summary>
public static class DiscountPolicyHelper
{
    public const string ShopPolicyForAi = """
        Discount policy (gift shop):
        - A product is "on offer" ONLY when catalog data shows list price (MRP) higher than selling price, or an explicit discount %.
        - Most products may have no individual discount — that is normal, not an error.
        - We do not invent shop-wide sales. There is no automatic discount on every item.
        - When a customer asks generally about discounts/offers/sales (not one specific item), explain that offers appear on selected products when marked in our catalog, and invite them to search or browse so discounted items show their reduced price.
        - When a specific item has no discount in the data, say clearly there is no active offer on that item right now.
        """;

    public static bool HasActiveDiscount(Product product) =>
        product.DiscountPercent is > 0
        || (product.ListPrice > product.GetEffectivePrice() && product.ListPrice > 0);

    public static string DescribeProductDiscount(Product product)
    {
        if (product.ListPrice > product.GetEffectivePrice() && product.ListPrice > 0)
        {
            var pct = product.DiscountPercent
                ?? Math.Round((1 - product.GetEffectivePrice() / product.ListPrice) * 100, 0);
            return $"{pct:0}% off (was ₹{product.ListPrice:0}, now ₹{product.GetEffectivePrice():0})";
        }

        if (product.DiscountPercent is > 0)
        {
            return $"{product.DiscountPercent:0}% off";
        }

        return "no active offer on this item";
    }
}
