using WhatsAppAI.Domain.Entities;

namespace WhatsAppAI.Application.Interfaces;

public interface IWhatsAppMessageQueueService
{
    /// <summary>Insert a job; returns false if this WhatsApp message id was already queued.</summary>
    Task<bool> TryEnqueueAsync(
        string customerPhoneNumber,
        string messageText,
        string? whatsAppMessageId,
        CancellationToken cancellationToken = default);

    Task<QueuedWhatsAppMessage?> ClaimNextAsync(CancellationToken cancellationToken = default);

    Task MarkCompletedAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task MarkFailedAsync(Guid jobId, string error, bool canRetry, CancellationToken cancellationToken = default);

    /// <summary>Reset jobs stuck in Processing (e.g. after deploy crash).</summary>
    Task ReclaimStaleProcessingAsync(TimeSpan staleAfter, CancellationToken cancellationToken = default);
}
