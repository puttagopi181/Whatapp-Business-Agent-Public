using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Application.Services;

public static class LastSearchResultsMediaHelper
{
    public static async Task<IReadOnlyList<string>> BuildCaptionsAsync(
        string captionQuery,
        IReadOnlyList<Product> products,
        IProductRagService rag,
        string conversationContext,
        CancellationToken cancellationToken = default)
    {
        if (products.Count == 0)
        {
            return [];
        }

        var recipientLabel = CustomerPreferenceHelper.TryExtractRecipientLabel(captionQuery);
        if (recipientLabel is not null)
        {
            return products
                .Select((p, i) => ProductResponseFormatter.FormatProductCaptionForRecipient(
                    p, i + 1, recipientLabel, captionQuery))
                .ToList();
        }

        return await rag.GenerateProductCaptionsAsync(
            captionQuery, products, conversationContext, cancellationToken);
    }

    public static void QueueAllMedia(
        IReadOnlyList<SearchResultItemState> results,
        IReadOnlyList<Product> products,
        ICollection<(string Url, string Caption)> images,
        ICollection<(string Url, string Caption)> videos,
        ICollection<string>? textMessages = null,
        IReadOnlyList<string>? personalizedCaptions = null)
    {
        for (var i = 0; i < results.Count; i++)
        {
            var item = results[i];
            var rawCaption = personalizedCaptions is not null
                             && i < personalizedCaptions.Count
                             && !string.IsNullOrWhiteSpace(personalizedCaptions[i])
                ? personalizedCaptions[i]!.Trim()
                : null;
            var caption = ProductResponseFormatter.FormatSearchResultCaption(item, rawCaption);

            if (i < products.Count)
            {
                ProductMediaHelper.QueueProductMedia(
                    products[i], caption, images, videos, textMessages,
                    skipAvailabilityNotes: true, sendTextWhenNoMedia: true);
                continue;
            }

            ProductMediaHelper.QueueSearchResultMedia(
                item, caption, images, videos, textMessages,
                skipAvailabilityNotes: true, sendTextWhenNoMedia: true);
        }
    }

    public static List<SearchResultItemState> RefreshMediaFromProducts(
        IReadOnlyList<SearchResultItemState> results,
        IReadOnlyList<Product> products)
    {
        var refreshed = new List<SearchResultItemState>(results.Count);
        for (var i = 0; i < results.Count; i++)
        {
            var item = results[i];
            if (i >= products.Count)
            {
                refreshed.Add(item);
                continue;
            }

            var product = products[i];
            item.ImageUrl = product.GetPrimaryImageUrl();
            item.VideoUrl = product.GetPrimaryVideoUrl() ?? string.Empty;
            refreshed.Add(item);
        }

        return refreshed;
    }
}
