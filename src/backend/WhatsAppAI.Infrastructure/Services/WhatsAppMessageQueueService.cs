using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;
using WhatsAppAI.Infrastructure.WhatsApp;

namespace WhatsAppAI.Infrastructure.Services;

public class WhatsAppMessageQueueService : IWhatsAppMessageQueueService
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly WhatsAppOptions _options;
    private readonly ILogger<WhatsAppMessageQueueService> _logger;

    public WhatsAppMessageQueueService(
        ApplicationDbContext context,
        IConfiguration configuration,
        WhatsAppOptions options,
        ILogger<WhatsAppMessageQueueService> logger)
    {
        _context = context;
        _configuration = configuration;
        _options = options;
        _logger = logger;
    }

    public async Task<bool> TryEnqueueAsync(
        string customerPhoneNumber,
        string messageText,
        string? whatsAppMessageId,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(whatsAppMessageId))
        {
            var exists = await _context.QueuedWhatsAppMessages
                .AnyAsync(q => q.WhatsAppMessageId == whatsAppMessageId, cancellationToken);
            if (exists)
            {
                _logger.LogInformation("Skipping duplicate queue entry for WhatsApp message {MessageId}", whatsAppMessageId);
                return false;
            }
        }

        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var now = DateTime.UtcNow;

        _context.QueuedWhatsAppMessages.Add(new QueuedWhatsAppMessage
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CustomerPhoneNumber = customerPhoneNumber.Trim(),
            MessageText = messageText,
            WhatsAppMessageId = whatsAppMessageId,
            Status = WhatsAppMessageQueueStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        });

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Failed to enqueue WhatsApp message {MessageId} (likely duplicate)", whatsAppMessageId);
            return false;
        }
    }

    public async Task<QueuedWhatsAppMessage?> ClaimNextAsync(CancellationToken cancellationToken = default)
    {
        var maxAttempts = Math.Max(1, _options.QueueMaxAttempts);

        var job = await _context.QueuedWhatsAppMessages
            .Where(q => q.Status == WhatsAppMessageQueueStatus.Pending && q.AttemptCount < maxAttempts)
            .OrderBy(q => q.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (job is null)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        job.Status = WhatsAppMessageQueueStatus.Processing;
        job.AttemptCount++;
        job.ProcessingStartedAt = now;
        job.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);

        return job;
    }

    public async Task MarkCompletedAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        var job = await _context.QueuedWhatsAppMessages.FindAsync([jobId], cancellationToken);
        if (job is null)
        {
            return;
        }

        var now = DateTime.UtcNow;
        job.Status = WhatsAppMessageQueueStatus.Completed;
        job.CompletedAt = now;
        job.UpdatedAt = now;
        job.LastError = null;
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkFailedAsync(
        Guid jobId,
        string error,
        bool canRetry,
        CancellationToken cancellationToken = default)
    {
        var job = await _context.QueuedWhatsAppMessages.FindAsync([jobId], cancellationToken);
        if (job is null)
        {
            return;
        }

        var now = DateTime.UtcNow;
        job.LastError = error.Length > 2000 ? error[..2000] : error;
        job.UpdatedAt = now;

        if (canRetry && job.AttemptCount < Math.Max(1, _options.QueueMaxAttempts))
        {
            job.Status = WhatsAppMessageQueueStatus.Pending;
            job.ProcessingStartedAt = null;
        }
        else
        {
            job.Status = WhatsAppMessageQueueStatus.Failed;
            job.CompletedAt = now;
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task ReclaimStaleProcessingAsync(TimeSpan staleAfter, CancellationToken cancellationToken = default)
    {
        var cutoff = DateTime.UtcNow - staleAfter;
        var stale = await _context.QueuedWhatsAppMessages
            .Where(q => q.Status == WhatsAppMessageQueueStatus.Processing
                && q.ProcessingStartedAt != null
                && q.ProcessingStartedAt < cutoff)
            .ToListAsync(cancellationToken);

        if (stale.Count == 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        foreach (var job in stale)
        {
            job.Status = WhatsAppMessageQueueStatus.Pending;
            job.ProcessingStartedAt = null;
            job.UpdatedAt = now;
            job.LastError = "Reclaimed after stale processing timeout";
        }

        await _context.SaveChangesAsync(cancellationToken);
        _logger.LogWarning("Reclaimed {Count} stale WhatsApp queue jobs", stale.Count);
    }
}
