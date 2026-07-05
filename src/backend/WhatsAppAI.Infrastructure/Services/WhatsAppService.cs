using Microsoft.Extensions.Logging;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.WhatsApp;

namespace WhatsAppAI.Infrastructure.Services;

public class WhatsAppService : IWhatsAppService
{
    private readonly MetaWhatsAppClient _metaClient;
    private readonly WhatsAppOptions _options;
    private readonly ILogger<WhatsAppService> _logger;

    public WhatsAppService(
        MetaWhatsAppClient metaClient,
        WhatsAppOptions options,
        ILogger<WhatsAppService> logger)
    {
        _metaClient = metaClient;
        _options = options;
        _logger = logger;
    }

    public bool IsConfigured => _options.IsConfigured;

    public async Task<bool> SendMessageAsync(string phoneNumber, string message)
    {
        if (!_options.IsConfigured)
        {
            _logger.LogWarning("WhatsApp not configured. Skipping send to {PhoneNumber}", phoneNumber);
            return false;
        }

        try
        {
            await _metaClient.SendTextMessageAsync(phoneNumber, message);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send WhatsApp text to {PhoneNumber}", phoneNumber);
            return false;
        }
    }

    public async Task<bool> SendImageAsync(string phoneNumber, string imageUrl, string caption = "")
    {
        if (!_options.IsConfigured)
        {
            _logger.LogWarning("WhatsApp not configured. Skipping image to {PhoneNumber}", phoneNumber);
            return false;
        }

        try
        {
            await _metaClient.SendImageMessageAsync(phoneNumber, imageUrl, caption);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send WhatsApp image to {PhoneNumber}: {Url}", phoneNumber, imageUrl);
            return false;
        }
    }

    public async Task<bool> SendVideoAsync(string phoneNumber, string videoUrl, string caption = "")
    {
        if (!_options.IsConfigured)
        {
            _logger.LogWarning("WhatsApp not configured. Skipping video to {PhoneNumber}", phoneNumber);
            return false;
        }

        try
        {
            await _metaClient.SendVideoMessageAsync(phoneNumber, videoUrl, caption);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send WhatsApp video to {PhoneNumber}: {Url}", phoneNumber, videoUrl);
            return false;
        }
    }

    public async Task<bool> SendInteractiveButtonsAsync(
        string phoneNumber,
        string bodyText,
        IReadOnlyList<(string Id, string Title)> buttons)
    {
        if (!_options.IsConfigured)
        {
            _logger.LogWarning("WhatsApp not configured. Skipping interactive message to {PhoneNumber}", phoneNumber);
            return false;
        }

        try
        {
            await _metaClient.SendInteractiveButtonsAsync(phoneNumber, bodyText, buttons);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send WhatsApp buttons to {PhoneNumber}", phoneNumber);
            return false;
        }
    }

    public async Task<bool> SendInteractiveListAsync(
        string phoneNumber,
        string bodyText,
        string buttonText,
        IReadOnlyList<(string Id, string Title, string Description)> rows)
    {
        if (!_options.IsConfigured)
        {
            _logger.LogWarning("WhatsApp not configured. Skipping list message to {PhoneNumber}", phoneNumber);
            return false;
        }

        try
        {
            await _metaClient.SendInteractiveListAsync(phoneNumber, bodyText, buttonText, rows);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send WhatsApp list to {PhoneNumber}", phoneNumber);
            return false;
        }
    }

    public async Task<bool> SendTemplateAsync(
        string phoneNumber,
        string templateName,
        IReadOnlyList<string> bodyParameters,
        CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
        {
            return false;
        }

        try
        {
            await _metaClient.SendTemplateMessageAsync(phoneNumber, templateName, "en", bodyParameters, cancellationToken);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Template {Template} failed for {Phone}; caller may fallback to text", templateName, phoneNumber);
            return false;
        }
    }

    public Task<bool> ValidateWebhookAsync(string token, string challenge)
    {
        var isValid = _options.IsWebhookVerificationConfigured
            && string.Equals(token, _options.VerifyToken, StringComparison.Ordinal);

        return Task.FromResult(isValid);
    }
}
