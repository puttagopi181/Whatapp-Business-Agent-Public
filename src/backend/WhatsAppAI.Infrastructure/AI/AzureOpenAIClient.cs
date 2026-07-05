using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace WhatsAppAI.Infrastructure.AI;

/// <summary>
/// HTTP client for Azure OpenAI chat and embedding deployments.
/// </summary>
public class AzureOpenAIClient : IInferenceClient
{
    private readonly HttpClient _httpClient;
    private readonly AIOptions _options;
    private readonly ILogger<AzureOpenAIClient> _logger;

    public AzureOpenAIClient(
        IHttpClientFactory httpClientFactory,
        AIOptions options,
        ILogger<AzureOpenAIClient> logger)
    {
        _httpClient = httpClientFactory.CreateClient(nameof(AzureOpenAIClient));
        _options = options;
        _logger = logger;
    }

    public async Task<float[]> GenerateEmbeddingAsync(string input, CancellationToken cancellationToken = default)
    {
        var deployment = _options.AzureOpenAI.EmbeddingDeployment;
        if (string.IsNullOrWhiteSpace(deployment))
        {
            throw new InvalidOperationException("AI:AzureOpenAI:EmbeddingDeployment is not configured.");
        }

        _logger.LogDebug("Azure OpenAI embedding deployment: {Deployment}", deployment);

        const int maxAttempts = 4;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            using var request = CreateEmbeddingRequest(deployment, input);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && attempt < maxAttempts)
            {
                var delayMs = attempt * 3000;
                _logger.LogWarning(
                    "Azure OpenAI embedding rate limit (attempt {Attempt}/{Max}). Retrying in {Delay}ms...",
                    attempt, maxAttempts, delayMs);
                await Task.Delay(delayMs, cancellationToken);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError(
                    "Azure OpenAI embedding failed ({StatusCode}): {Body}",
                    response.StatusCode,
                    body);
                throw new InvalidOperationException(
                    $"Azure OpenAI embedding request failed: {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            var result = System.Text.Json.JsonSerializer.Deserialize<AzureEmbeddingsResponse>(body)
                ?? throw new InvalidOperationException("Empty embedding response from Azure OpenAI.");

            if (result.Data.Count == 0 || result.Data[0].Embedding.Length == 0)
            {
                throw new InvalidOperationException("Azure OpenAI returned no embedding data.");
            }

            return result.Data[0].Embedding;
        }

        throw new InvalidOperationException("Azure OpenAI embedding request failed after retries.");
    }

    public async Task<string> ChatCompleteAsync(
        string systemPrompt,
        string userMessage,
        CancellationToken cancellationToken = default,
        int? maxTokens = null)
    {
        var deployment = _options.AzureOpenAI.ChatDeployment;
        if (string.IsNullOrWhiteSpace(deployment))
        {
            throw new InvalidOperationException("AI:AzureOpenAI:ChatDeployment is not configured.");
        }

        using var request = CreateChatRequest(deployment, systemPrompt, userMessage, maxTokens);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Azure OpenAI chat failed ({StatusCode}): {Body}", response.StatusCode, body);
            throw new InvalidOperationException($"Azure OpenAI chat failed: {(int)response.StatusCode}");
        }

        var result = System.Text.Json.JsonSerializer.Deserialize<AzureChatResponse>(body)
            ?? throw new InvalidOperationException("Empty chat response from Azure OpenAI.");

        var content = result.Choices.FirstOrDefault()?.Message.Content;
        return string.IsNullOrWhiteSpace(content) ? string.Empty : content.Trim();
    }

    private HttpRequestMessage CreateChatRequest(
        string deployment,
        string systemPrompt,
        string userMessage,
        int? maxTokens)
    {
        var url = BuildDeploymentUrl(deployment, "chat/completions");
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("api-key", _options.ApiKey);
        request.Content = JsonContent.Create(new AzureChatRequest
        {
            Messages =
            [
                new AzureChatMessage { Role = "system", Content = systemPrompt },
                new AzureChatMessage { Role = "user", Content = userMessage }
            ],
            MaxCompletionTokens = maxTokens
        });
        return request;
    }

    private HttpRequestMessage CreateEmbeddingRequest(string deployment, string input)
    {
        var url = BuildDeploymentUrl(deployment, "embeddings");
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("api-key", _options.ApiKey);
        request.Content = JsonContent.Create(new AzureEmbeddingsRequest
        {
            Input = input,
            Dimensions = _options.EmbeddingDimensions
        });
        return request;
    }

    private string BuildDeploymentUrl(string deployment, string operation)
    {
        var endpoint = _options.AzureOpenAI.Endpoint.TrimEnd('/');
        var apiVersion = _options.AzureOpenAI.ApiVersion;
        return $"{endpoint}/openai/deployments/{Uri.EscapeDataString(deployment)}/{operation}?api-version={Uri.EscapeDataString(apiVersion)}";
    }

    private sealed class AzureChatRequest
    {
        [JsonPropertyName("messages")]
        public List<AzureChatMessage> Messages { get; set; } = [];

        [JsonPropertyName("max_completion_tokens")]
        public int? MaxCompletionTokens { get; set; }
    }

    private sealed class AzureChatMessage
    {
        [JsonPropertyName("role")]
        public string Role { get; set; } = string.Empty;

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;
    }

    private sealed class AzureChatResponse
    {
        [JsonPropertyName("choices")]
        public List<AzureChatChoice> Choices { get; set; } = [];
    }

    private sealed class AzureChatChoice
    {
        [JsonPropertyName("message")]
        public AzureChatMessage Message { get; set; } = new();
    }

    private sealed class AzureEmbeddingsRequest
    {
        [JsonPropertyName("input")]
        public string Input { get; set; } = string.Empty;

        [JsonPropertyName("dimensions")]
        public int Dimensions { get; set; }
    }

    private sealed class AzureEmbeddingsResponse
    {
        [JsonPropertyName("data")]
        public List<AzureEmbeddingData> Data { get; set; } = [];
    }

    private sealed class AzureEmbeddingData
    {
        [JsonPropertyName("embedding")]
        public float[] Embedding { get; set; } = [];
    }
}
