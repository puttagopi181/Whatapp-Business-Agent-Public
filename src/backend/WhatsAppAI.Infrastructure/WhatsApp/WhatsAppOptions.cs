namespace WhatsAppAI.Infrastructure.WhatsApp;

public class WhatsAppOptions
{
    public const string SectionName = "WhatsApp";

    public string BusinessAccountId { get; set; } = string.Empty;
    public string PhoneNumberId { get; set; } = string.Empty;
    public string AccessToken { get; set; } = string.Empty;
    public string VerifyToken { get; set; } = string.Empty;
    public string AppSecret { get; set; } = string.Empty;
    public string ApiVersion { get; set; } = "v19.0";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(PhoneNumberId)
        && !PhoneNumberId.StartsWith("your-", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(AccessToken)
        && !AccessToken.StartsWith("your-", StringComparison.OrdinalIgnoreCase)
        && !AccessToken.Contains("${", StringComparison.Ordinal);

    public string GetNotConfiguredHint()
    {
        if (IsConfigured)
        {
            return "WhatsApp outbound is configured — status notifications will be sent when you update orders.";
        }

        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(PhoneNumberId) || PhoneNumberId.StartsWith("your-", StringComparison.OrdinalIgnoreCase))
        {
            missing.Add("WhatsApp__PhoneNumberId");
        }

        if (string.IsNullOrWhiteSpace(AccessToken)
            || AccessToken.StartsWith("your-", StringComparison.OrdinalIgnoreCase)
            || AccessToken.Contains("${", StringComparison.Ordinal))
        {
            missing.Add("WhatsApp__AccessToken");
        }

        return missing.Count == 0
            ? "WhatsApp outbound is not configured on the API server. Set WhatsApp__PhoneNumberId and WhatsApp__AccessToken in Render → Environment (local appsettings are not used when admin calls Render)."
            : $"WhatsApp outbound is not configured on the API server. Set {string.Join(" and ", missing)} in Render → Environment → redeploy. Local appsettings.local.json does not apply to the cloud API.";
    }

    public bool IsWebhookVerificationConfigured =>
        !string.IsNullOrWhiteSpace(VerifyToken)
        && !VerifyToken.StartsWith("your-", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// When true, the webhook enqueues inbound messages and returns 200 immediately; a background worker
    /// runs the same orchestrator synchronously per message (recommended on Render — Meta requires a fast 200).
    /// When false, processing runs inside the webhook request (local dev only; long AI replies may time out).
    /// This does not queue outbound WhatsApp sends — those are always sent one-by-one in order.
    /// </summary>
    public bool ProcessMessagesAsync { get; set; } = true;

    /// <summary>Pause between outbound WhatsApp API calls to avoid Meta rate limits on burst replies.</summary>
    public int InterMessageDelayMs { get; set; } = 400;

    public int QueueMaxAttempts { get; set; } = 3;

    public int QueuePollIntervalMs { get; set; } = 1000;

    public int QueueStaleProcessingMinutes { get; set; } = 10;

    /// <summary>Reclaim jobs stuck in Processing during the worker loop (not only on startup).</summary>
    public int QueueStaleReclaimIntervalSeconds { get; set; } = 60;

    /// <summary>Max seconds for one queued message (agent + tools + outbound sends) before retry/fail.</summary>
    public int QueueProcessingTimeoutSeconds { get; set; } = 180;
}
