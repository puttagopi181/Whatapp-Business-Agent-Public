using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Application.Services;

public static class ProductMediaHelper
{
    public static void QueueProductMedia(
        Product product,
        string caption,
        ICollection<(string Url, string Caption)> images,
        ICollection<(string Url, string Caption)> videos,
        ICollection<string>? textMessages = null,
        bool skipAvailabilityNotes = false,
        bool sendTextWhenNoMedia = false)
    {
        QueueMediaUrls(
            product.GetPrimaryImageUrl(),
            product.GetPrimaryVideoUrl(),
            product.Name,
            caption,
            images,
            videos,
            textMessages,
            skipAvailabilityNotes,
            sendTextWhenNoMedia);
    }

    public static void QueueSearchResultMedia(
        SearchResultItemState item,
        string caption,
        ICollection<(string Url, string Caption)> images,
        ICollection<(string Url, string Caption)> videos,
        ICollection<string>? textMessages = null,
        bool skipAvailabilityNotes = false,
        bool sendTextWhenNoMedia = false)
    {
        QueueMediaUrls(
            item.ImageUrl,
            item.VideoUrl,
            item.Name,
            caption,
            images,
            videos,
            textMessages,
            skipAvailabilityNotes,
            sendTextWhenNoMedia);
    }

    /// <summary>
    /// Queue both image and video when available (explicit media resend requests).
    /// </summary>
    public static void QueueSearchResultMediaAll(
        SearchResultItemState item,
        string caption,
        ICollection<(string Url, string Caption)> images,
        ICollection<(string Url, string Caption)> videos,
        ICollection<string>? textMessages = null)
    {
        var imageUrl = WhatsAppMediaUrlHelper.NormalizeImageUrl(item.ImageUrl);
        var videoUrl = WhatsAppMediaUrlHelper.NormalizeVideoUrl(item.VideoUrl);
        var hasImage = !string.IsNullOrWhiteSpace(imageUrl);
        var hasVideo = !string.IsNullOrWhiteSpace(videoUrl);

        if (hasVideo)
        {
            videos.Add((videoUrl!, caption));
        }

        if (hasImage)
        {
            images.Add((imageUrl, caption));
        }

        if (!hasImage && !hasVideo)
        {
            textMessages?.Add(BuildNoMediaMessage(item.Name, caption, item.ImageUrl, item.VideoUrl));
        }
    }

    private static void QueueMediaUrls(
        string? rawImageUrl,
        string? rawVideoUrl,
        string productName,
        string caption,
        ICollection<(string Url, string Caption)> images,
        ICollection<(string Url, string Caption)> videos,
        ICollection<string>? textMessages,
        bool skipAvailabilityNotes,
        bool sendTextWhenNoMedia)
    {
        var imageUrl = WhatsAppMediaUrlHelper.NormalizeImageUrl(rawImageUrl);
        var videoUrl = WhatsAppMediaUrlHelper.NormalizeVideoUrl(rawVideoUrl);
        var hasImage = !string.IsNullOrWhiteSpace(imageUrl);
        var hasVideo = !string.IsNullOrWhiteSpace(videoUrl);

        if (skipAvailabilityNotes && sendTextWhenNoMedia && textMessages is not null && !hasImage && !hasVideo)
        {
            textMessages.Add(caption);
        }

        // One media message per product in search results — prefer video when both exist.
        if (hasVideo)
        {
            videos.Add((videoUrl!, caption));
        }
        else if (hasImage)
        {
            images.Add((imageUrl, caption));
        }

        if (skipAvailabilityNotes)
        {
            return;
        }

        if (!hasImage && !hasVideo)
        {
            textMessages?.Add(BuildNoMediaMessage(productName, caption, rawImageUrl, rawVideoUrl));
        }
    }

    private static string BuildNoMediaMessage(
        string productName,
        string caption,
        string? rawImageUrl,
        string? rawVideoUrl)
    {
        var issue = WhatsAppMediaUrlHelper.DescribeMediaIssue(rawImageUrl, rawVideoUrl);
        if (!string.IsNullOrWhiteSpace(issue))
        {
            return $"{caption}\n({productName}: media not deliverable on WhatsApp — {issue})";
        }

        return $"{caption}\n(No photo or video available for {productName} yet.)";
    }

    public static string BuildAvailabilityNote(string productName, bool hasImage, bool hasVideo) =>
        string.Empty;
}
