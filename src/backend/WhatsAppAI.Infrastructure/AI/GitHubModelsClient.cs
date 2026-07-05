using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace WhatsAppAI.Infrastructure.AI;

/// <summary>
/// HTTP client for GitHub Models inference API (embeddings and chat).
/// </summary>
public class GitHubModelsClient
{
    private readonly HttpClient _httpClient;
    private readonly AIOptions _options;
    private readonly ILogger<GitHubModelsClient> _logger;

    public GitHubModelsClient(
        IHttpClientFactory httpClientFactory,
        AIOptions options,
        ILogger<GitHubModelsClient> logger)
    {
        _httpClient = httpClientFactory.CreateClient(nameof(GitHubModelsClient));
        _options = options;
        _logger = logger;
    }

    public async Task<float[]> GenerateEmbeddingAsync(string input, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Calling GitHub Models embeddings: {Model}", _options.EmbeddingModel);

        const int maxAttempts = 4;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            using var request = CreateEmbeddingRequest(input);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && attempt < maxAttempts)
            {
                var delayMs = attempt * 3000;
                _logger.LogWarning(
                    "GitHub Models rate limit (attempt {Attempt}/{Max}). Retrying in {Delay}ms...",
                    attempt, maxAttempts, delayMs);
                await Task.Delay(delayMs, cancellationToken);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError(
                    "GitHub Models embedding request failed ({StatusCode}): {Body}",
                    response.StatusCode,
                    body);
                throw new InvalidOperationException(
                    $"GitHub Models embedding request failed: {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            var result = System.Text.Json.JsonSerializer.Deserialize<GitHubEmbeddingsResponse>(body)
                ?? throw new InvalidOperationException("Empty embedding response from GitHub Models.");

            if (result.Data.Count == 0 || result.Data[0].Embedding.Length == 0)
            {
                throw new InvalidOperationException("GitHub Models returned no embedding data.");
            }

            var embedding = result.Data[0].Embedding;
            _logger.LogInformation("Embedding generated: {Dimensions} dimensions", embedding.Length);
            return embedding;
        }

        throw new InvalidOperationException("GitHub Models embedding request failed after retries.");
    }

    private HttpRequestMessage CreateEmbeddingRequest(string input)
    {
        var url = $"{_options.GitHubModels.BaseUrl.TrimEnd('/')}/embeddings";
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", _options.GitHubModels.ApiVersion);
        request.Content = JsonContent.Create(new GitHubEmbeddingsRequest
        {
            Model = _options.EmbeddingModel,
            Input = input,
            Dimensions = _options.EmbeddingDimensions,
            EncodingFormat = "float"
        });
        return request;
    }

    public async Task<string> ChatCompleteAsync(
        string systemPrompt,
        string userMessage,
        CancellationToken cancellationToken = default,
        int? maxTokens = null)
    {
        var url = $"{_options.GitHubModels.BaseUrl.TrimEnd('/')}/chat/completions";

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", _options.GitHubModels.ApiVersion);

        request.Content = JsonContent.Create(new GitHubChatRequest
        {
            Model = _options.Model,
            Messages =
            [
                new GitHubChatMessage { Role = "system", Content = systemPrompt },
                new GitHubChatMessage { Role = "user", Content = userMessage }
            ],
            Temperature = 0.2f,
            MaxTokens = maxTokens
        });

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("GitHub Models chat failed ({StatusCode}): {Body}", response.StatusCode, body);
            throw new InvalidOperationException($"GitHub Models chat failed: {(int)response.StatusCode}");
        }

        var result = System.Text.Json.JsonSerializer.Deserialize<GitHubChatResponse>(body)
            ?? throw new InvalidOperationException("Empty chat response from GitHub Models.");

        var content = result.Choices.FirstOrDefault()?.Message.Content;
        return string.IsNullOrWhiteSpace(content) ? "{}" : content;
    }

    private sealed class GitHubChatRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        [JsonPropertyName("messages")]
        public List<GitHubChatMessage> Messages { get; set; } = [];

        [JsonPropertyName("temperature")]
        public float Temperature { get; set; }

        [JsonPropertyName("max_tokens")]
        public int? MaxTokens { get; set; }
    }

    private sealed class GitHubChatMessage
    {
        [JsonPropertyName("role")]
        public string Role { get; set; } = string.Empty;

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;
    }

    private sealed class GitHubChatResponse
    {
        [JsonPropertyName("choices")]
        public List<GitHubChatChoice> Choices { get; set; } = [];
    }

    private sealed class GitHubChatChoice
    {
        [JsonPropertyName("message")]
        public GitHubChatMessage Message { get; set; } = new();
    }

    private sealed class GitHubEmbeddingsRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        [JsonPropertyName("input")]
        public string Input { get; set; } = string.Empty;

        [JsonPropertyName("dimensions")]
        public int Dimensions { get; set; }

        [JsonPropertyName("encoding_format")]
        public string EncodingFormat { get; set; } = "float";
    }

    private sealed class GitHubEmbeddingsResponse
    {
        [JsonPropertyName("data")]
        public List<GitHubEmbeddingData> Data { get; set; } = [];
    }

    private sealed class GitHubEmbeddingData
    {
        [JsonPropertyName("embedding")]
        public float[] Embedding { get; set; } = [];
    }
}
