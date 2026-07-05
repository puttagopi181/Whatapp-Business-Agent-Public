namespace WhatsAppAI.Application.Models;

/// <summary>
/// One message in the current shopping session for SK ChatHistory / intent prompts.
/// </summary>
public sealed record ChatTurn(bool IsFromCustomer, string Content, DateTime CreatedAt);
