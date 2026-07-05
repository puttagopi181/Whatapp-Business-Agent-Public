using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using Microsoft.SemanticKernel.Embeddings;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.AI;

namespace WhatsAppAI.Infrastructure.Services;

/// <summary>
/// Generates embeddings via GitHub Models (default) or OpenAI.
/// </summary>
public class EmbeddingService : IEmbeddingService
{
    private readonly AIOptions _options;
    private readonly GitHubModelsClient? _gitHubModelsClient;
    private readonly ILogger<EmbeddingService> _logger;
    private readonly object _kernelLock = new();
    private Kernel? _kernel;

    public EmbeddingService(
        IConfiguration configuration,
        ILogger<EmbeddingService> logger,
        GitHubModelsClient? gitHubModelsClient = null)
    {
        _options = configuration.GetSection(AIOptions.SectionName).Get<AIOptions>() ?? new AIOptions();
        _logger = logger;
        _gitHubModelsClient = gitHubModelsClient;
    }

    public async Task<float[]> GenerateEmbeddingAsync(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new ArgumentException("Content is required.", nameof(content));
        }

        if (!_options.IsConfigured)
        {
            throw new InvalidOperationException("AI:ApiKey is not configured.");
        }

        var preview = content.Length > 50 ? content[..50] + "..." : content;
        _logger.LogInformation(
            "Generating embedding via {Provider} for: {Preview}",
            _options.Provider,
            preview);

        if (_options.IsGitHubModels)
        {
            if (_gitHubModelsClient is null)
            {
                throw new InvalidOperationException("GitHub Models client is not registered.");
            }

            return await _gitHubModelsClient.GenerateEmbeddingAsync(content);
        }

        var embeddingService = GetOpenAiEmbeddingGenerationService();
        var embedding = await embeddingService.GenerateEmbeddingAsync(content);
        return embedding.ToArray();
    }

    public async Task<float[]> GenerateProductEmbeddingAsync(Domain.Entities.Product product)
    {
        var content = Domain.Entities.Product.GetEmbeddingContent(product);
        return await GenerateEmbeddingAsync(content);
    }

    private ITextEmbeddingGenerationService GetOpenAiEmbeddingGenerationService()
    {
        if (_kernel is not null)
        {
            return _kernel.GetRequiredService<ITextEmbeddingGenerationService>();
        }

        lock (_kernelLock)
        {
            if (_kernel is not null)
            {
                return _kernel.GetRequiredService<ITextEmbeddingGenerationService>();
            }

            // OpenAI provider uses bare model name (text-embedding-3-small)
            var model = _options.EmbeddingModel.Contains('/')
                ? _options.EmbeddingModel.Split('/')[1]
                : _options.EmbeddingModel;

            var kernelBuilder = Kernel.CreateBuilder();
            kernelBuilder.AddOpenAITextEmbeddingGeneration(model, _options.ApiKey);
            _kernel = kernelBuilder.Build();
            return _kernel.GetRequiredService<ITextEmbeddingGenerationService>();
        }
    }
}
