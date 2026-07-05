using System.Text;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Application.Services;

public static class ProductResponseFormatter
{
    public static string FormatSearchIntro(int count, string? queryHint = null)
    {
        if (count == 0)
        {
            return "Sorry, I couldn't find matching gifts. Try different keywords or a higher budget.";
        }

        return queryHint is null
            ? $"Here are {count} gift ideas for you:"
            : $"Here are {count} ideas for \"{queryHint}\":";
    }

    public static string FormatCatalogIntro(int count) =>
        count == 1
            ? "Here's everything we have in stock right now:"
            : $"Here's our full catalog — {count} gifts in stock:";

    public static string FormatProductListText(IReadOnlyList<Product> products) =>
        string.Join("\n\n", products.Select((p, i) => FormatProductCaption(p, i + 1)));

    public static string FormatProductCaption(Product product, int index, string? personalizedBlurb = null)
    {
        var blurb = string.IsNullOrWhiteSpace(personalizedBlurb)
            ? BuildReadableBlurb(product)
            : personalizedBlurb.Trim();

        var priceLine = FormatPriceLine(product);
        var skuLine = string.IsNullOrWhiteSpace(product.Sku) ? string.Empty : $"\nID: {product.Sku}";

        return $"#{index}. {product.Name}{skuLine}\n{priceLine}\n{blurb}";
    }

    /// <summary>
    /// Product card using catalog facts + the recipient phrase the customer actually used (no LLM recipient guess).
    /// </summary>
    public static string FormatProductCaptionForRecipient(
        Product product,
        int index,
        string recipientLabel,
        string latestMessage)
    {
        var tagHint = CustomerPreferenceHelper.FilterCatalogTags(product.Tags, latestMessage);
        var tagText = tagHint.Count > 0
            ? string.Join(", ", tagHint.Take(3))
            : product.Category;
        var blurb = string.IsNullOrWhiteSpace(tagText)
            ? $"A thoughtful gift for {recipientLabel}."
            : $"A thoughtful {tagText} gift for {recipientLabel}.";

        return FormatProductCaption(product, index, blurb);
    }

    public static string BuildReadableBlurb(Product product)
    {
        var source = !string.IsNullOrWhiteSpace(product.AiSummary)
            ? product.AiSummary!
            : product.Description;

        return TruncateAtSentenceBoundary(source.Trim(), WhatsAppProductBlurbMaxLength);
    }

    public const int WhatsAppProductBlurbMaxLength = 380;

    public static string TruncateAtSentenceBoundary(string text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length <= maxLength)
        {
            return text.Trim();
        }

        var slice = text[..maxLength];
        var lastSentenceEnd = -1;
        for (var i = slice.Length - 1; i >= maxLength / 3; i--)
        {
            if (slice[i] is '.' or '!' or '?')
            {
                lastSentenceEnd = i;
                break;
            }
        }

        if (lastSentenceEnd >= 0)
        {
            return slice[..(lastSentenceEnd + 1)].Trim();
        }

        var lastSpace = slice.LastIndexOf(' ');
        return lastSpace > 0 ? slice[..lastSpace].Trim() + "…" : slice.Trim() + "…";
    }

    public static string FormatSearchResultCaption(SearchResultItemState item, string? personalizedBlurb = null) =>
        NormalizeSearchResultCaption(item, personalizedBlurb);

    public static string NormalizeSearchResultCaption(SearchResultItemState item, string? rawCaption)
    {
        var blurb = ExtractBlurbFromCaption(rawCaption, item);
        var skuLine = string.IsNullOrWhiteSpace(item.Sku) ? string.Empty : $"\nID: {item.Sku}";
        return $"#{item.Index}. {item.Name}{skuLine}\n₹{item.Price:0}\n{blurb}";
    }

    private static string ExtractBlurbFromCaption(string? rawCaption, SearchResultItemState item)
    {
        if (string.IsNullOrWhiteSpace(rawCaption))
        {
            return TruncateAtSentenceBoundary(item.Description, WhatsAppProductBlurbMaxLength);
        }

        var lines = rawCaption.Trim().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var bodyLines = lines
            .Where(l => !l.StartsWith('#')
                        && !l.StartsWith("ID:", StringComparison.OrdinalIgnoreCase)
                        && !l.StartsWith("₹")
                        && !l.StartsWith("Rs", StringComparison.OrdinalIgnoreCase))
            .Where(l => !string.Equals(l.Trim(), item.Name, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var body = bodyLines.Count > 0
            ? string.Join(' ', bodyLines)
            : TruncateAtSentenceBoundary(item.Description, WhatsAppProductBlurbMaxLength);

        return TruncateAtSentenceBoundary(body, WhatsAppProductBlurbMaxLength);
    }

    public static string FormatCatalogForAi(IReadOnlyList<SearchResultItemState> items)
    {
        if (items.Count == 0)
        {
            return string.Empty;
        }

        return string.Join("\n", items.Select(item =>
        {
            var discount = item.ListPrice > item.Price && item.ListPrice > 0
                ? $"{Math.Round((1 - item.Price / item.ListPrice) * 100, 0):0}% off"
                : item.DiscountPercent is > 0
                    ? $"{item.DiscountPercent:0}% off"
                    : "no discount";
            return $"{item.Index}. {item.Name} | SKU:{item.Sku} | sell ₹{item.Price} | list ₹{item.ListPrice} | {discount} | stock {item.StockQuantity}\n   {Truncate(item.Description, 120)}";
        }));
    }

    private static string FormatPriceLine(Product product)
    {
        if (product.ListPrice > product.Price && product.ListPrice > 0)
        {
            var discount = product.DiscountPercent ?? Math.Round((1 - product.Price / product.ListPrice) * 100, 0);
            return $"₹{product.Price:0} (~{discount:0}% off, was ₹{product.ListPrice:0})";
        }

        return $"₹{product.Price:0}";
    }

    public static List<SearchResultItemState> ToSearchResultState(IReadOnlyList<Product> products)
    {
        return products.Select((product, i) => new SearchResultItemState
        {
            Index = i + 1,
            ProductId = product.Id,
            Name = product.Name,
            Price = product.GetEffectivePrice(),
            ListPrice = product.ListPrice,
            DiscountPercent = product.DiscountPercent,
            StockQuantity = product.StockQuantity,
            Sku = product.Sku,
            ImageUrl = product.GetPrimaryImageUrl(),
            VideoUrl = product.GetPrimaryVideoUrl() ?? string.Empty,
            Description = !string.IsNullOrWhiteSpace(product.AiSummary) ? product.AiSummary! : product.Description
        }).ToList();
    }

    public static string FormatCompactProductIndex(IReadOnlyList<Product> products) =>
        string.Join("\n", products.Select((p, i) => $"{i + 1}. {p.Name} — ₹{p.GetEffectivePrice():0}"));

    public static IEnumerable<string> SplitForWhatsApp(string text, int maxLength = 3800)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
        {
            yield return text;
            yield break;
        }

        var lines = text.Split('\n');
        var chunk = new StringBuilder();
        foreach (var line in lines)
        {
            if (chunk.Length + line.Length + 1 > maxLength && chunk.Length > 0)
            {
                yield return chunk.ToString().TrimEnd();
                chunk.Clear();
            }

            chunk.AppendLine(line);
        }

        if (chunk.Length > 0)
        {
            yield return chunk.ToString().TrimEnd();
        }
    }

    public static string FormatCartSummary(ConversationSessionState session)
    {
        if (session.Cart.Count == 0)
        {
            return "Cart is empty.";
        }

        var lines = session.Cart.Select((item, i) =>
            $"{i + 1}. {item.Name} x{item.Quantity} — ₹{item.UnitPrice * item.Quantity:0}");

        var total = session.Cart.Sum(i => i.UnitPrice * i.Quantity);
        return "Your cart:\n" + string.Join("\n", lines) + $"\nTotal: ₹{total:0}";
    }

    public static string FormatDeliverySummary(DeliveryAddressState delivery)
    {
        if (!delivery.HasAnyField)
        {
            return "No delivery address saved.";
        }

        var lines = new List<string> { $"To: {delivery.RecipientName}" };
        if (!string.IsNullOrWhiteSpace(delivery.AddressLine))
        {
            lines.Add(delivery.AddressLine);
        }

        if (!string.IsNullOrWhiteSpace(delivery.Landmark))
        {
            lines.Add($"Landmark: {delivery.Landmark}");
        }

        if (!string.IsNullOrWhiteSpace(delivery.City) || !string.IsNullOrWhiteSpace(delivery.Pincode))
        {
            lines.Add($"{delivery.City}, {delivery.Pincode}".Trim(' ', ','));
        }

        if (!string.IsNullOrWhiteSpace(delivery.ContactPhone))
        {
            lines.Add($"Phone: {DeliveryPhoneHelper.FormatForDisplay(DeliveryPhoneHelper.NormalizeWhatsAppNumber(delivery.ContactPhone))}");
        }

        return string.Join("\n", lines.Where(l => !string.IsNullOrWhiteSpace(l)));
    }

    private static string Truncate(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..maxLength] + "...";
}
