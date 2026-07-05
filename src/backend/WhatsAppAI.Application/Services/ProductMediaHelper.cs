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
        var rawImageUrl = product.GetPrimaryImageUrl();
        var rawVideoUrl = product.GetPrimaryVideoUrl();
        var imageUrl = WhatsAppMediaUrlHelper.NormalizeImageUrl(rawImageUrl);
        var videoUrl = WhatsAppMediaUrlHelper.NormalizeVideoUrl(rawVideoUrl);
        var hasImage = !string.IsNullOrWhiteSpace(imageUrl);
        var hasVideo = !string.IsNullOrWhiteSpace(videoUrl);

        // When sendTextWhenNoMedia is set (named recipient / show-all), always queue the text card
        // first. Media is sent afterward as enrichment — Meta often accepts image API calls but
        // never delivers when the URL is unreachable, so text-first guarantees WhatsApp delivery.
        if (skipAvailabilityNotes && sendTextWhenNoMedia && textMessages is not null)
        {
            textMessages.Add(caption);
        }

        // One media message per product — prefer video when both exist (fewer API calls).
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

        var note = BuildAvailabilityNote(product.Name, hasImage, hasVideo);
        if (!string.IsNullOrWhiteSpace(note))
        {
            textMessages?.Add(note);
        }
        else if (!hasImage && !hasVideo)
        {
            textMessages?.Add($"{caption}\n(No photo or video available for this item yet.)");
        }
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
        var imageUrl = WhatsAppMediaUrlHelper.NormalizeImageUrl(item.ImageUrl);
        var videoUrl = WhatsAppMediaUrlHelper.NormalizeVideoUrl(item.VideoUrl);
        var hasImage = !string.IsNullOrWhiteSpace(imageUrl);
        var hasVideo = !string.IsNullOrWhiteSpace(videoUrl);

        if (skipAvailabilityNotes && sendTextWhenNoMedia && textMessages is not null)
        {
            textMessages.Add(caption);
        }

        if (hasVideo)
        {
            videos.Add((videoUrl, caption));
        }
        else if (hasImage)
        {
            images.Add((imageUrl, caption));
        }

        if (skipAvailabilityNotes)
        {
            return;
        }

        var note = BuildAvailabilityNote(item.Name, hasImage, hasVideo);
        if (!string.IsNullOrWhiteSpace(note))
        {
            textMessages?.Add(note);
        }
        else if (!hasImage && !hasVideo)
        {
            textMessages?.Add($"{caption}\n(No photo or video available for this item yet.)");
        }
    }

    public static string BuildAvailabilityNote(string productName, bool hasImage, bool hasVideo)
    {
        if (hasImage && hasVideo)
        {
            return string.Empty;
        }

        if (hasImage)
        {
            return $"{productName}: photo attached (no product video yet).";
        }

        if (hasVideo)
        {
            return $"{productName}: video attached (no product photo yet).";
        }

        return $"{productName}: no photo or video available yet.";
    }
}
