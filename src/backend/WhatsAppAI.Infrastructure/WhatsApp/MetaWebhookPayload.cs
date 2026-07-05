using System.Text.Json.Serialization;

namespace WhatsAppAI.Infrastructure.WhatsApp;

public class MetaWebhookPayload
{
    [JsonPropertyName("object")]
    public string? Object { get; set; }

    [JsonPropertyName("entry")]
    public List<MetaWebhookEntry> Entry { get; set; } = [];
}

public class MetaWebhookEntry
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("changes")]
    public List<MetaWebhookChange> Changes { get; set; } = [];
}

public class MetaWebhookChange
{
    [JsonPropertyName("field")]
    public string? Field { get; set; }

    [JsonPropertyName("value")]
    public MetaWebhookValue? Value { get; set; }
}

public class MetaWebhookValue
{
    [JsonPropertyName("messaging_product")]
    public string? MessagingProduct { get; set; }

    [JsonPropertyName("metadata")]
    public MetaWebhookMetadata? Metadata { get; set; }

    [JsonPropertyName("messages")]
    public List<MetaIncomingMessage> Messages { get; set; } = [];

    [JsonPropertyName("statuses")]
    public List<object> Statuses { get; set; } = [];
}

public class MetaWebhookMetadata
{
    [JsonPropertyName("display_phone_number")]
    public string? DisplayPhoneNumber { get; set; }

    [JsonPropertyName("phone_number_id")]
    public string? PhoneNumberId { get; set; }
}

public class MetaIncomingMessage
{
    [JsonPropertyName("from")]
    public string? From { get; set; }

    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("timestamp")]
    public string? Timestamp { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("text")]
    public MetaMessageText? Text { get; set; }

    [JsonPropertyName("interactive")]
    public MetaMessageInteractive? Interactive { get; set; }
}

public class MetaMessageInteractive
{
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("button_reply")]
    public MetaButtonReply? ButtonReply { get; set; }

    [JsonPropertyName("list_reply")]
    public MetaListReply? ListReply { get; set; }
}

public class MetaListReply
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;
}

public class MetaButtonReply
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }
}

public class MetaMessageText
{
    [JsonPropertyName("body")]
    public string? Body { get; set; }
}
