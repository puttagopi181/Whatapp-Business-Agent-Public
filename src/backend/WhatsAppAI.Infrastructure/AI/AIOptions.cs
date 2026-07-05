namespace WhatsAppAI.Infrastructure.AI;

public class AIOptions
{
    public const string SectionName = "AI";

    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gpt-5-mini";
    public string EmbeddingModel { get; set; } = "text-embedding-3-small";
    public int EmbeddingDimensions { get; set; } = 1536;
    /// <summary>One-time startup job: index products missing embeddings (uses marker file so it runs only once).</summary>
    public bool IndexMissingEmbeddingsOnce { get; set; } = false;
    /// <summary>Delay between embedding API calls to reduce rate-limit pressure.</summary>
    public int EmbeddingRequestDelayMs { get; set; } = 2500;
    public AzureOpenAIOptions AzureOpenAI { get; set; } = new();

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApiKey)
        && !IsPlaceholderApiKey(ApiKey)
        && AzureOpenAI.IsConfigured;

    public string GetSkChatModelId() => AzureOpenAI.ChatDeployment;

    private static bool IsPlaceholderApiKey(string apiKey) =>
        apiKey.Equals("your-azure-openai-key", StringComparison.OrdinalIgnoreCase)
        || apiKey.Contains("${", StringComparison.Ordinal);
}

public class AzureOpenAIOptions
{
    /// <summary>Resource endpoint, e.g. https://your-resource.openai.azure.com/</summary>
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>Azure deployment name for chat (not the base model id).</summary>
    public string ChatDeployment { get; set; } = string.Empty;

    /// <summary>Azure deployment name for embeddings.</summary>
    public string EmbeddingDeployment { get; set; } = string.Empty;

    /// <summary>Azure OpenAI REST api-version query parameter.</summary>
    public string ApiVersion { get; set; } = "2024-10-21";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Endpoint)
        && !string.IsNullOrWhiteSpace(ChatDeployment)
        && !string.IsNullOrWhiteSpace(EmbeddingDeployment);
}
