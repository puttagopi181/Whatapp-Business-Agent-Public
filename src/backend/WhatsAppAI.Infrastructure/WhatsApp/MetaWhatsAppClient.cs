using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace WhatsAppAI.Infrastructure.WhatsApp;

public class MetaWhatsAppClient
{
    private readonly HttpClient _httpClient;
    private readonly WhatsAppOptions _options;
    private readonly ILogger<MetaWhatsAppClient> _logger;

    public MetaWhatsAppClient(
        IHttpClientFactory httpClientFactory,
        WhatsAppOptions options,
        ILogger<MetaWhatsAppClient> logger)
    {
        _httpClient = httpClientFactory.CreateClient(nameof(MetaWhatsAppClient));
        _options = options;
        _logger = logger;
    }

    public async Task SendTextMessageAsync(string toPhoneNumber, string message, CancellationToken cancellationToken = default)
    {
        foreach (var chunk in SplitText(message, 4096))
        {
            var payload = new
            {
                messaging_product = "whatsapp",
                to = NormalizePhoneNumber(toPhoneNumber),
                type = "text",
                text = new { body = chunk }
            };

            await SendPayloadAsync(payload, cancellationToken);
        }
    }

    private static IEnumerable<string> SplitText(string message, int maxLength)
    {
        if (string.IsNullOrEmpty(message))
        {
            yield break;
        }

        if (message.Length <= maxLength)
        {
            yield return message;
            yield break;
        }

        for (var i = 0; i < message.Length; i += maxLength)
        {
            yield return message.Substring(i, Math.Min(maxLength, message.Length - i));
        }
    }

    public async Task SendImageMessageAsync(
        string toPhoneNumber,
        string imageUrl,
        string caption,
        CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            messaging_product = "whatsapp",
            to = NormalizePhoneNumber(toPhoneNumber),
            type = "image",
            image = new { link = imageUrl, caption }
        };

        await SendPayloadAsync(payload, cancellationToken);
    }

    public async Task SendVideoMessageAsync(
        string toPhoneNumber,
        string videoUrl,
        string caption,
        CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            messaging_product = "whatsapp",
            to = NormalizePhoneNumber(toPhoneNumber),
            type = "video",
            video = new { link = videoUrl, caption }
        };

        await SendPayloadAsync(payload, cancellationToken);
    }

    public async Task SendInteractiveButtonsAsync(
        string toPhoneNumber,
        string bodyText,
        IReadOnlyList<(string Id, string Title)> buttons,
        CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            messaging_product = "whatsapp",
            to = NormalizePhoneNumber(toPhoneNumber),
            type = "interactive",
            interactive = new
            {
                type = "button",
                body = new { text = bodyText },
                action = new
                {
                    buttons = buttons.Take(3).Select(button => new
                    {
                        type = "reply",
                        reply = new
                        {
                            id = button.Id,
                            title = button.Title.Length > 20 ? button.Title[..20] : button.Title
                        }
                    }).ToArray()
                }
            }
        };

        await SendPayloadAsync(payload, cancellationToken);
    }

    public async Task SendInteractiveListAsync(
        string toPhoneNumber,
        string bodyText,
        string buttonText,
        IReadOnlyList<(string Id, string Title, string Description)> rows,
        CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            messaging_product = "whatsapp",
            to = NormalizePhoneNumber(toPhoneNumber),
            type = "interactive",
            interactive = new
            {
                type = "list",
                body = new { text = bodyText.Length > 1024 ? bodyText[..1024] : bodyText },
                action = new
                {
                    button = buttonText.Length > 20 ? buttonText[..20] : buttonText,
                    sections = new[]
                    {
                        new
                        {
                            title = "Products",
                            rows = rows.Take(10).Select(row => new
                            {
                                id = row.Id.Length > 200 ? row.Id[..200] : row.Id,
                                title = row.Title.Length > 24 ? row.Title[..24] : row.Title,
                                description = row.Description.Length > 72 ? row.Description[..72] : row.Description
                            }).ToArray()
                        }
                    }
                }
            }
        };

        await SendPayloadAsync(payload, cancellationToken);
    }

    public async Task SendTemplateMessageAsync(
        string toPhoneNumber,
        string templateName,
        string languageCode,
        IReadOnlyList<string> bodyParameters,
        CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            messaging_product = "whatsapp",
            to = NormalizePhoneNumber(toPhoneNumber),
            type = "template",
            template = new
            {
                name = templateName,
                language = new { code = languageCode },
                components = bodyParameters.Count == 0
                    ? Array.Empty<object>()
                    : new object[]
                    {
                        new
                        {
                            type = "body",
                            parameters = bodyParameters.Select(p => new
                            {
                                type = "text",
                                text = p
                            }).ToArray()
                        }
                    }
            }
        };

        await SendPayloadAsync(payload, cancellationToken);
    }

    public bool ValidateSignature(string? signatureHeader, string rawBody)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader) || string.IsNullOrWhiteSpace(_options.AppSecret))
        {
            return false;
        }

        if (!signatureHeader.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var expectedSignature = signatureHeader["sha256=".Length..];
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_options.AppSecret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(rawBody));
        var computed = Convert.ToHexString(hash).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(computed),
            Encoding.UTF8.GetBytes(expectedSignature.ToLowerInvariant()));
    }

    private async Task SendPayloadAsync(object payload, CancellationToken cancellationToken)
    {
        if (!_options.IsConfigured)
        {
            throw new InvalidOperationException("WhatsApp API is not configured.");
        }

        var url = $"https://graph.facebook.com/{_options.ApiVersion}/{_options.PhoneNumberId}/messages";

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.AccessToken);
        request.Content = JsonContent.Create(payload);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("WhatsApp send failed ({StatusCode}): {Body}", response.StatusCode, body);
            throw new InvalidOperationException($"WhatsApp API error: {(int)response.StatusCode}");
        }

        _logger.LogInformation("WhatsApp message sent successfully");
    }

    private static string NormalizePhoneNumber(string phoneNumber) =>
        new string(phoneNumber.Where(char.IsDigit).ToArray());
}
