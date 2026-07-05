namespace WhatsAppAI.Infrastructure.AI;

/// <summary>
/// Chat completions and embeddings via Azure OpenAI.
/// </summary>
public interface IInferenceClient
{
    Task<string> ChatCompleteAsync(
        string systemPrompt,
        string userMessage,
        CancellationToken cancellationToken = default,
        int? maxTokens = null);

    Task<float[]> GenerateEmbeddingAsync(string input, CancellationToken cancellationToken = default);
}
