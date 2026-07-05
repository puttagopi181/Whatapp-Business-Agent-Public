using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

namespace WhatsAppAI.Infrastructure.Services;

public class WebhookDedupService : IWebhookDedupService
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;

    public WebhookDedupService(ApplicationDbContext context, IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
    }

    public async Task<bool> TryMarkProcessedAsync(string messageId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(messageId))
        {
            return true;
        }

        var exists = await _context.ProcessedWhatsAppMessages
            .AnyAsync(m => m.MessageId == messageId, cancellationToken);
        if (exists)
        {
            return false;
        }

        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var now = DateTime.UtcNow;
        _context.ProcessedWhatsAppMessages.Add(new ProcessedWhatsAppMessage
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            MessageId = messageId,
            ProcessedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        });

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }
}
