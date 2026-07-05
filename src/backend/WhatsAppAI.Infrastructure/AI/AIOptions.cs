namespace WhatsAppAI.Infrastructure.AI;

public class AIOptions
{
    public const string SectionName = "AI";

    /// <summary>
    /// AI provider: GitHubModels or OpenAI
    /// </summary>
    public string Provider { get; set; } = "GitHubModels";

    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "openai/gpt-4o-mini";
    public string EmbeddingModel { get; set; } = "openai/text-embedding-3-small";
    public int EmbeddingDimensions { get; set; } = 1536;
    /// <summary>One-time startup job: index products missing embeddings (uses marker file so it runs only once).</summary>
    public bool IndexMissingEmbeddingsOnce { get; set; } = false;
    /// <summary>Delay between embedding API calls to avoid GitHub Models rate limits.</summary>
    public int EmbeddingRequestDelayMs { get; set; } = 2500;
    public GitHubModelsOptions GitHubModels { get; set; } = new();

    public bool IsGitHubModels =>
        Provider.Equals("GitHubModels", StringComparison.OrdinalIgnoreCase);

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApiKey)
        && !IsPlaceholderApiKey(ApiKey);

    private static bool IsPlaceholderApiKey(string apiKey) =>
        apiKey.StartsWith("sk-your-", StringComparison.OrdinalIgnoreCase)
        || apiKey.StartsWith("ghp_your-", StringComparison.OrdinalIgnoreCase)
        || apiKey.StartsWith("github_pat_your-", StringComparison.OrdinalIgnoreCase)
        || apiKey.Equals("your-github-token", StringComparison.OrdinalIgnoreCase)
        || apiKey.Contains("${", StringComparison.Ordinal);
}

public class GitHubModelsOptions
{
    public string BaseUrl { get; set; } = "https://models.github.ai/inference";
    public string ApiVersion { get; set; } = "2026-03-10";
}
