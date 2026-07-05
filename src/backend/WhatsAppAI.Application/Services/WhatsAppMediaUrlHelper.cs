namespace WhatsAppAI.Application.Services;

/// <summary>
/// Normalizes product media URLs for Meta WhatsApp Cloud API delivery.
/// Browsers may render URLs that Meta rejects (WebP, wrong resource type, non-MP4 video).
/// </summary>
public static class WhatsAppMediaUrlHelper
{
    private const int MaxWhatsAppImageBytes = 5 * 1024 * 1024;

    public static string NormalizeImageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        var trimmed = url.Trim();

        if (trimmed.Contains("/raw/upload/", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        if (trimmed.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)
            || trimmed.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)
            || trimmed.EndsWith(".heic", StringComparison.OrdinalIgnoreCase)
            || trimmed.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase)
            || trimmed.EndsWith(".tiff", StringComparison.OrdinalIgnoreCase)
            || trimmed.EndsWith(".tif", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        if (IsCloudinaryUrl(trimmed) && trimmed.Contains("/image/upload/", StringComparison.OrdinalIgnoreCase))
        {
            return InjectCloudinaryTransform(trimmed, "/image/upload/", "f_jpg,q_auto:good,w_1600");
        }

        return trimmed;
    }

    public static string NormalizeVideoUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        var trimmed = url.Trim();

        if (!IsSupportedVideoUrl(trimmed))
        {
            return string.Empty;
        }

        if (IsCloudinaryUrl(trimmed) && trimmed.Contains("/video/upload/", StringComparison.OrdinalIgnoreCase))
        {
            return InjectCloudinaryTransform(trimmed, "/video/upload/", "f_mp4,q_auto:good");
        }

        return trimmed;
    }

    public static bool IsSupportedVideoUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        var trimmed = url.Trim();

        if (trimmed.Contains("/video/upload/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return trimmed.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)
               || trimmed.EndsWith(".3gp", StringComparison.OrdinalIgnoreCase)
               || trimmed.EndsWith(".3gpp", StringComparison.OrdinalIgnoreCase);
    }

    public static string DescribeMediaIssue(string? imageUrl, string? videoUrl)
    {
        if (!string.IsNullOrWhiteSpace(videoUrl) && !IsSupportedVideoUrl(videoUrl))
        {
            return "Video URL is not MP4/Cloudinary video — WhatsApp will skip it; use MP4 or rely on the image.";
        }

        var normalized = NormalizeImageUrl(imageUrl);
        if (string.IsNullOrWhiteSpace(normalized) && !string.IsNullOrWhiteSpace(imageUrl))
        {
            return "Image URL uses an unsupported format (WebP/GIF/raw) for WhatsApp image messages.";
        }

        return string.Empty;
    }

    private static bool IsCloudinaryUrl(string url) =>
        url.Contains("res.cloudinary.com", StringComparison.OrdinalIgnoreCase);

    private static string InjectCloudinaryTransform(string url, string uploadSegment, string transform)
    {
        if (url.Contains($"/{transform}/", StringComparison.OrdinalIgnoreCase))
        {
            return url;
        }

        var index = url.IndexOf(uploadSegment, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return url;
        }

        var insertAt = index + uploadSegment.Length;
        return url.Insert(insertAt, $"{transform}/");
    }

    public static int MaxImageBytes => MaxWhatsAppImageBytes;
}
