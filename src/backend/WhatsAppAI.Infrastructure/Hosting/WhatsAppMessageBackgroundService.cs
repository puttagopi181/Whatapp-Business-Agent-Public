using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.WhatsApp;

namespace WhatsAppAI.Infrastructure.Hosting;

/// <summary>
/// Processes queued WhatsApp messages outside the webhook HTTP request (avoids Render timeout).
/// </summary>
public class WhatsAppMessageBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly WhatsAppOptions _options;
    private readonly ILogger<WhatsAppMessageBackgroundService> _logger;
    private DateTime _lastStaleReclaimUtc = DateTime.MinValue;

    private const string LlmUnavailableMessage =
        "We're having trouble connecting to our AI assistant right now. Please try again in a moment.";

    public WhatsAppMessageBackgroundService(
        IServiceScopeFactory scopeFactory,
        WhatsAppOptions options,
        ILogger<WhatsAppMessageBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.ProcessMessagesAsync)
        {
            _logger.LogInformation("WhatsApp async queue worker disabled (ProcessMessagesAsync=false)");
            return;
        }

        await ReclaimStaleJobsAsync(stoppingToken);

        var pollMs = Math.Max(250, _options.QueuePollIntervalMs);
        _logger.LogInformation("WhatsApp message queue worker started (poll {PollMs}ms)", pollMs);

        while (!stoppingToken.IsCancellationRequested)
        {
            await ReclaimStaleJobsIfDueAsync(stoppingToken);

            var processed = await TryProcessOneAsync(stoppingToken);
            if (!processed)
            {
                await Task.Delay(pollMs, stoppingToken);
            }
        }
    }

    private async Task ReclaimStaleJobsIfDueAsync(CancellationToken cancellationToken)
    {
        var intervalSeconds = Math.Max(30, _options.QueueStaleReclaimIntervalSeconds);
        if (DateTime.UtcNow - _lastStaleReclaimUtc < TimeSpan.FromSeconds(intervalSeconds))
        {
            return;
        }

        _lastStaleReclaimUtc = DateTime.UtcNow;
        await ReclaimStaleJobsAsync(cancellationToken);
    }

    private async Task ReclaimStaleJobsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var queue = scope.ServiceProvider.GetRequiredService<IWhatsAppMessageQueueService>();
        await queue.ReclaimStaleProcessingAsync(
            TimeSpan.FromMinutes(Math.Max(1, _options.QueueStaleProcessingMinutes)),
            cancellationToken);
    }

    private async Task<bool> TryProcessOneAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var queue = scope.ServiceProvider.GetRequiredService<IWhatsAppMessageQueueService>();
        var job = await queue.ClaimNextAsync(cancellationToken);
        if (job is null)
        {
            return false;
        }

        _logger.LogInformation(
            "Processing queued WhatsApp message {JobId} from {Phone} (attempt {Attempt})",
            job.Id,
            job.CustomerPhoneNumber,
            job.AttemptCount);

        try
        {
            var orchestrator = scope.ServiceProvider.GetRequiredService<IMessageOrchestrator>();
            var timeoutSeconds = Math.Max(60, _options.QueueProcessingTimeoutSeconds);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

            try
            {
                await orchestrator.ProcessIncomingMessageAsync(
                    job.CustomerPhoneNumber,
                    job.MessageText,
                    sendWhatsAppResponses: true,
                    timeoutCts.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException(
                    $"WhatsApp message processing exceeded {timeoutSeconds}s for job {job.Id}");
            }

            await queue.MarkCompletedAsync(job.Id, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Queued WhatsApp message {JobId} failed for {Phone}: {Error}",
                job.Id,
                job.CustomerPhoneNumber,
                ex.InnerException?.Message ?? ex.Message);

            var canRetry = job.AttemptCount < Math.Max(1, _options.QueueMaxAttempts);
            await queue.MarkFailedAsync(job.Id, ex.Message, canRetry, cancellationToken);

            if (!canRetry)
            {
                await TrySendFailureNoticeAsync(scope, job.CustomerPhoneNumber, cancellationToken);
            }
        }

        return true;
    }

    private async Task TrySendFailureNoticeAsync(
        IServiceScope scope,
        string phone,
        CancellationToken cancellationToken)
    {
        if (!_options.IsConfigured)
        {
            return;
        }

        try
        {
            var whatsApp = scope.ServiceProvider.GetRequiredService<IWhatsAppService>();
            await whatsApp.SendMessageAsync(phone, LlmUnavailableMessage);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send queue failure notice to {Phone}", phone);
        }
    }
}
