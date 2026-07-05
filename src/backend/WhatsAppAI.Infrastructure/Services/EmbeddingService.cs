using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.AI;

namespace WhatsAppAI.Infrastructure.Services;

/// <summary>
/// Generates embeddings via Azure OpenAI.
/// </summary>
public class EmbeddingService : IEmbeddingService
{
    private readonly AIOptions _options;
    private readonly IInferenceClient _inferenceClient;
    private readonly ILogger<EmbeddingService> _logger;

    public EmbeddingService(
        IConfiguration configuration,
        IInferenceClient inferenceClient,
        ILogger<EmbeddingService> logger)
    {
        _options = configuration.GetSection(AIOptions.SectionName).Get<AIOptions>() ?? new AIOptions();
        _inferenceClient = inferenceClient;
        _logger = logger;
    }

    public async Task<float[]> GenerateEmbeddingAsync(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new ArgumentException("Content is required.", nameof(content));
        }

        if (!_options.IsConfigured)
        {
            throw new InvalidOperationException("AI:ApiKey and AI:AzureOpenAI settings are not configured.");
        }

        var preview = content.Length > 50 ? content[..50] + "..." : content;
        _logger.LogInformation(
            "Generating embedding via Azure OpenAI ({Deployment}) for: {Preview}",
            _options.AzureOpenAI.EmbeddingDeployment,
            preview);

        return await _inferenceClient.GenerateEmbeddingAsync(content);
    }

    public async Task<float[]> GenerateProductEmbeddingAsync(Domain.Entities.Product product)
    {
        var content = Domain.Entities.Product.GetEmbeddingContent(product);
        return await GenerateEmbeddingAsync(content);
    }
}
