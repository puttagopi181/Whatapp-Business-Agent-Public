namespace WhatsAppAI.Application.Services;

public static class MediaRequestHelper
{
    public static bool IsMediaRequest(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        var lower = message.ToLowerInvariant();
        return lower.Contains("image")
            || lower.Contains("photo")
            || lower.Contains("picture")
            || lower.Contains("video")
            || lower.Contains("media")
            || lower.Contains("see them")
            || lower.Contains("can't see")
            || lower.Contains("cannot see")
            || lower.Contains("don't see")
            || lower.Contains("do not see")
            || lower.Contains("where is")
            || lower.Contains("where are")
            || lower.Contains("share in the chat");
    }

    public static bool IsVagueProductReference(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return true;
        }

        var lower = message.ToLowerInvariant();
        return IsMediaRequest(lower)
            || lower is "yes" or "ok" or "okay"
            || lower.Contains("the product")
            || lower.Contains("this product")
            || lower.Contains("that product")
            || lower.Contains("show it")
            || lower.Contains("share it");
    }

    public static bool ClaimsMediaWasSent(string reply)
    {
        if (string.IsNullOrWhiteSpace(reply))
        {
            return false;
        }

        var lower = reply.ToLowerInvariant();
        return lower.Contains("sent the image")
            || lower.Contains("sent the photo")
            || lower.Contains("sent images")
            || lower.Contains("sent the video")
            || lower.Contains("shared the image")
            || lower.Contains("shared images")
            || lower.Contains("i've sent")
            || lower.Contains("i have sent")
            || lower.Contains("i've shared")
            || (lower.Contains("sent") && (lower.Contains("image") || lower.Contains("photo") || lower.Contains("video") || lower.Contains("picture")));
    }
}
