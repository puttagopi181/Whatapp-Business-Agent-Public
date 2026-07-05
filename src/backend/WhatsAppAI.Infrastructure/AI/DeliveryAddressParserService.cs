using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Infrastructure.AI;

namespace WhatsAppAI.Infrastructure.AI;

/// <summary>
/// Extracts structured delivery fields from free-form WhatsApp messages (AI + regex fallback).
/// </summary>
public class DeliveryAddressParserService : IDeliveryAddressParser
{
    private readonly GitHubModelsClient? _gitHubModelsClient;
    private readonly AIOptions _aiOptions;
    private readonly ILogger<DeliveryAddressParserService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public DeliveryAddressParserService(
        AIOptions aiOptions,
        ILogger<DeliveryAddressParserService> logger,
        GitHubModelsClient? gitHubModelsClient = null)
    {
        _aiOptions = aiOptions;
        _logger = logger;
        _gitHubModelsClient = gitHubModelsClient;
    }

    public async Task<ParsedDeliveryAddress?> ParseAsync(
        string customerMessage,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(customerMessage))
        {
            return null;
        }

        if (!TryExtractPincode(customerMessage, out var pincode))
        {
            return null;
        }

        if (_aiOptions.IsConfigured && _gitHubModelsClient is not null)
        {
            try
            {
                var parsed = await ParseViaModelAsync(customerMessage, cancellationToken);
                if (parsed is not null && parsed.HasMinimumFields)
                {
                    parsed = EnrichWithContactPhone(parsed, customerMessage);
                    parsed = parsed with { Pincode = NormalizePincode(parsed.Pincode) };
                    return parsed;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "AI delivery address parse failed; using regex fallback.");
            }
        }

        return ParseWithHeuristics(customerMessage, pincode);
    }

    private async Task<ParsedDeliveryAddress?> ParseViaModelAsync(
        string customerMessage,
        CancellationToken cancellationToken)
    {
        const string systemPrompt = """
            Extract delivery address fields from a WhatsApp checkout message.
            Return ONLY valid JSON:
            {
              "recipientName": "string",
              "addressLine": "string — house/flat, street, area",
              "city": "string",
              "pincode": "6 digits only",
              "landmark": "string or null",
              "contactPhone": "10-digit Indian mobile if present, else empty string"
            }
            The customer is placing an order — this is NOT a product search.
            """;

        var content = await _gitHubModelsClient!.ChatCompleteAsync(
            systemPrompt,
            customerMessage,
            cancellationToken,
            maxTokens: 300);

        var json = ExtractJson(content);
        return JsonSerializer.Deserialize<ParsedDeliveryAddress>(json, JsonOptions);
    }

    private static ParsedDeliveryAddress? ParseWithHeuristics(string message, string pincode)
    {
        var text = message.Trim();
        var withoutPincode = Regex.Replace(
            text,
            @"(?i)(pin\s*code|pincode)\s*(is|:)?\s*\d{6}",
            string.Empty).Trim();

        withoutPincode = Regex.Replace(withoutPincode, @"\b\d{6}\b", string.Empty).Trim(' ', ',', '.');

        var parts = withoutPincode
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.Length > 0)
            .ToList();

        if (parts.Count == 0)
        {
            return null;
        }

        var recipientName = parts[0];
        recipientName = Regex.Replace(recipientName, @"(?i)^full address is this\s*", string.Empty).Trim();

        string? city = null;
        string addressLine;

        if (parts.Count >= 3)
        {
            city = parts[^1];
            addressLine = string.Join(", ", parts.Skip(1).Take(parts.Count - 2));
        }
        else if (parts.Count == 2)
        {
            var second = parts[1];
            if (second.Contains("hyderabad", StringComparison.OrdinalIgnoreCase)
                || second.Length < 40)
            {
                city = second;
                addressLine = "Address as shared";
            }
            else
            {
                addressLine = second;
                city = "Hyderabad";
            }
        }
        else
        {
            addressLine = parts[0];
            city = "Hyderabad";
            recipientName = "Customer";
        }

        city ??= "Hyderabad";

        var parsed = new ParsedDeliveryAddress
        {
            RecipientName = recipientName,
            AddressLine = addressLine,
            City = city,
            Pincode = pincode
        };

        return EnrichWithContactPhone(parsed, message);
    }

    private static ParsedDeliveryAddress EnrichWithContactPhone(ParsedDeliveryAddress parsed, string message)
    {
        if (!string.IsNullOrWhiteSpace(parsed.ContactPhone)
            && DeliveryPhoneHelper.TryParse(parsed.ContactPhone, out var existing))
        {
            return parsed with { ContactPhone = existing };
        }

        if (DeliveryPhoneHelper.TryParse(message, out var phone))
        {
            return parsed with { ContactPhone = phone };
        }

        return parsed;
    }

    internal static bool TryExtractPincode(string message, out string pincode)
    {
        pincode = string.Empty;
        var match = Regex.Match(message, @"\b(\d{6})\b");
        if (!match.Success)
        {
            return false;
        }

        pincode = match.Groups[1].Value;
        return true;
    }

    private static string NormalizePincode(string pincode) =>
        new string(pincode.Where(char.IsDigit).ToArray());

    private static string ExtractJson(string content)
    {
        var start = content.IndexOf('{');
        var end = content.LastIndexOf('}');
        return start >= 0 && end > start ? content[start..(end + 1)] : content;
    }
}
