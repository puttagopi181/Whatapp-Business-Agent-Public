namespace WhatsAppAI.Application.Configuration;

/// <summary>
/// Controls when shopping session state (cart, delivery, AI context) is reset.
/// WhatsApp chat deletion is not detectable — idle expiry + greeting fresh-start approximate a new chat.
/// </summary>
public class ConversationOptions
{
    public const string SectionName = "Conversation";

    /// <summary>
    /// After this many hours without a message, cart and delivery are cleared and AI ignores older messages.
    /// </summary>
    public int SessionIdleExpiryHours { get; set; } = 24;

    /// <summary>
    /// If the customer sends a greeting after this many minutes of silence, treat it as a fresh chat
    /// (clears cart — e.g. they deleted the WhatsApp thread and said hi again).
    /// </summary>
    public int FreshStartOnGreetingAfterMinutes { get; set; } = 2;

    /// <summary>
    /// Append a short tip on how to reset the conversation (start over / main menu).
    /// </summary>
    public bool AppendResetHintToReplies { get; set; } = true;

    /// <summary>
    /// Maximum messages from the current session (since last reset) sent to SK ChatHistory.
    /// 0 = send the full session transcript (recommended).
    /// </summary>
    public int MaxMessagesInAiContext { get; set; } = 0;

    /// <summary>
    /// Enables admin clear-all for conversations and orders. Off by default — set
    /// Conversation__EnableTestingDataReset=true in Render (or appsettings) to show testing tools.
    /// </summary>
    public bool EnableTestingDataReset { get; set; } = false;
}
