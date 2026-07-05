namespace WhatsAppAI.Domain.Interfaces;

/// <summary>
/// Interface for WhatsApp integration service
/// </summary>
public interface IWhatsAppService
{
    bool IsConfigured { get; }
    Task<bool> SendMessageAsync(string phoneNumber, string message);
    Task<bool> SendImageAsync(string phoneNumber, string imageUrl, string caption = "");
    Task<bool> SendVideoAsync(string phoneNumber, string videoUrl, string caption = "");
    Task<bool> SendInteractiveButtonsAsync(
        string phoneNumber,
        string bodyText,
        IReadOnlyList<(string Id, string Title)> buttons);

    Task<bool> SendInteractiveListAsync(
        string phoneNumber,
        string bodyText,
        string buttonText,
        IReadOnlyList<(string Id, string Title, string Description)> rows);
    Task<bool> SendTemplateAsync(
        string phoneNumber,
        string templateName,
        IReadOnlyList<string> bodyParameters,
        CancellationToken cancellationToken = default);
    Task<bool> ValidateWebhookAsync(string token, string challenge);
}
