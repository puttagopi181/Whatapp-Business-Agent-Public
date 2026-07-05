namespace WhatsAppAI.Domain.Interfaces;

using WhatsAppAI.Domain.Entities;

/// <summary>
/// Interface for embedding service to generate vector embeddings
/// </summary>
public interface IEmbeddingService
{
    Task<float[]> GenerateEmbeddingAsync(string content);
    Task<float[]> GenerateProductEmbeddingAsync(Product product);
}
