using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.AI;

namespace WhatsAppAI.Infrastructure.Data.Seed;

public static class EmbeddingSeeder
{
    private const string MarkerFileName = "embeddings-indexed.marker";

    public static async Task TryOneTimeIndexAsync(
        ApplicationDbContext context,
        IEmbeddingService embeddingService,
        IConfiguration configuration,
        string contentRootPath,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var options = configuration.GetSection(AIOptions.SectionName).Get<AIOptions>() ?? new AIOptions();

        if (!options.IndexMissingEmbeddingsOnce)
        {
            return;
        }

        if (!options.IsConfigured)
        {
            logger.LogInformation("Skipping one-time embedding index. Configure AI:ApiKey.");
            return;
        }

        var markerPath = GetMarkerPath(contentRootPath);
        if (File.Exists(markerPath))
        {
            logger.LogInformation("One-time embedding index already completed (marker file exists).");
            return;
        }

        await IndexMissingEmbeddingsAsync(
            context, embeddingService, options, logger, cancellationToken);

        var remaining = await context.Products
            .CountAsync(p => p.Embedding == null && p.IsActive, cancellationToken);

        if (remaining == 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
            await File.WriteAllTextAsync(markerPath, DateTime.UtcNow.ToString("O"), cancellationToken);
            logger.LogInformation("One-time embedding index complete. Marker written to {Path}.", markerPath);
        }
        else
        {
            logger.LogInformation(
                "{Remaining} products still need embeddings. Restart API later or use admin 'Index for AI search'.",
                remaining);
        }
    }

    public static async Task<EmbeddingIndexResult> IndexMissingEmbeddingsAsync(
        ApplicationDbContext context,
        IEmbeddingService embeddingService,
        IConfiguration configuration,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var options = configuration.GetSection(AIOptions.SectionName).Get<AIOptions>() ?? new AIOptions();
        return await IndexMissingEmbeddingsAsync(
            context, embeddingService, options, logger, cancellationToken);
    }

    private static async Task<EmbeddingIndexResult> IndexMissingEmbeddingsAsync(
        ApplicationDbContext context,
        IEmbeddingService embeddingService,
        AIOptions options,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            return new EmbeddingIndexResult(0, 0, "AI:ApiKey is not configured.");
        }

        var productsWithoutEmbeddings = await context.Products
            .Where(p => p.Embedding == null && p.IsActive)
            .OrderBy(p => p.CreatedAt)
            .ToListAsync(cancellationToken);

        if (productsWithoutEmbeddings.Count == 0)
        {
            return new EmbeddingIndexResult(0, 0, "All active products already have embeddings.");
        }

        logger.LogInformation("Indexing embeddings for {Count} products...", productsWithoutEmbeddings.Count);

        var generated = 0;
        var failed = 0;
        string? lastError = null;

        foreach (var product in productsWithoutEmbeddings)
        {
            try
            {
                if (generated > 0 && options.EmbeddingRequestDelayMs > 0)
                {
                    await Task.Delay(options.EmbeddingRequestDelayMs, cancellationToken);
                }

                product.Embedding = await embeddingService.GenerateProductEmbeddingAsync(product);
                product.UpdatedAt = DateTime.UtcNow;
                await context.SaveChangesAsync(cancellationToken);
                generated++;
                logger.LogInformation("Indexed {Current}/{Total}: {Name}", generated, productsWithoutEmbeddings.Count, product.Name);
            }
            catch (Exception ex)
            {
                failed++;
                lastError = ex.Message;
                logger.LogWarning(ex, "Embedding index stopped at product {ProductId} ({Name}).", product.Id, product.Name);
                break;
            }
        }

        var message = failed > 0
            ? $"Indexed {generated} products. Stopped early: {lastError}"
            : $"Indexed {generated} products.";

        return new EmbeddingIndexResult(generated, failed, message);
    }

    public static string GetMarkerPath(string contentRootPath) =>
        Path.Combine(contentRootPath, ".data", MarkerFileName);
}

public record EmbeddingIndexResult(int Indexed, int Failed, string Message);
