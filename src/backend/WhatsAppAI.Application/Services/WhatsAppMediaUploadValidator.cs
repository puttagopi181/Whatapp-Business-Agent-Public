namespace WhatsAppAI.Application.Services;

/// <summary>
/// Validates admin uploads against Meta WhatsApp Cloud API media rules.
/// </summary>
public static class WhatsAppMediaUploadValidator
{
    public const long MaxImageBytes = 5 * 1024 * 1024;
    public const long MaxVideoBytes = 16 * 1024 * 1024;

    private static readonly HashSet<string> AllowedImageContentTypes =
        new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png" };

    private static readonly HashSet<string> AllowedImageExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png" };

    private static readonly HashSet<string> AllowedVideoContentTypes =
        new(StringComparer.OrdinalIgnoreCase) { "video/mp4" };

    private static readonly HashSet<string> AllowedVideoExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".mp4" };

    public static string? ValidateImage(string fileName, string contentType, long length)
    {
        if (length <= 0)
        {
            return "Image file is required.";
        }

        if (length > MaxImageBytes)
        {
            return "Image must be 5 MB or smaller for WhatsApp delivery.";
        }

        var ext = Path.GetExtension(fileName);
        if (!AllowedImageExtensions.Contains(ext))
        {
            return "WhatsApp only accepts JPG or PNG images (.jpg, .jpeg, .png). WebP, GIF, and AVIF are not supported.";
        }

        if (!string.IsNullOrWhiteSpace(contentType)
            && !AllowedImageContentTypes.Contains(contentType.Split(';')[0].Trim()))
        {
            return "WhatsApp only accepts JPEG or PNG images.";
        }

        return null;
    }

    public static string? ValidateVideo(string fileName, string contentType, long length)
    {
        if (length <= 0)
        {
            return "Video file is required.";
        }

        if (length > MaxVideoBytes)
        {
            return "Video must be 16 MB or smaller for WhatsApp delivery.";
        }

        var ext = Path.GetExtension(fileName);
        if (!AllowedVideoExtensions.Contains(ext))
        {
            return "WhatsApp only accepts MP4 video (.mp4). AVI, MOV, and WebM are not supported.";
        }

        if (!string.IsNullOrWhiteSpace(contentType)
            && !AllowedVideoContentTypes.Contains(contentType.Split(';')[0].Trim()))
        {
            return "WhatsApp only accepts MP4 video (video/mp4).";
        }

        return null;
    }
}
