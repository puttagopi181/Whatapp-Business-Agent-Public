using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

namespace WhatsAppAI.Infrastructure.Services;

public class ConversationQueryService : IConversationQueryService
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;

    public ConversationQueryService(ApplicationDbContext context, IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
    }

    public async Task<IReadOnlyList<ConversationSummaryDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        return await _context.Conversations
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId)
            .OrderByDescending(c => c.LastMessageAt)
            .Select(c => new ConversationSummaryDto
            {
                Id = c.Id,
                CustomerPhoneNumber = c.CustomerPhoneNumber,
                LastMessageAt = c.LastMessageAt,
                MessageCount = c.Messages.Count
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<ConversationDetailDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        var conversation = await _context.Conversations
            .AsNoTracking()
            .Include(c => c.Messages.OrderBy(m => m.CreatedAt))
            .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId, cancellationToken);

        if (conversation is null) return null;

        var orders = await _context.Orders
            .AsNoTracking()
            .Where(o => o.TenantId == tenantId
                && (o.ConversationId == id || o.CustomerPhoneNumber == conversation.CustomerPhoneNumber))
            .OrderByDescending(o => o.CreatedAt)
            .Take(10)
            .Select(o => new OrderSummaryDto
            {
                Id = o.Id,
                Status = o.Status.ToString(),
                TotalAmount = o.TotalAmount,
                CreatedAt = o.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return new ConversationDetailDto
        {
            Id = conversation.Id,
            CustomerPhoneNumber = conversation.CustomerPhoneNumber,
            LastMessageAt = conversation.LastMessageAt,
            Orders = orders,
            Messages = conversation.Messages.Select(m => new ConversationMessageDto
            {
                Id = m.Id,
                SenderPhoneNumber = m.SenderPhoneNumber,
                Content = m.Content,
                IsFromCustomer = m.IsFromCustomer,
                MessageType = m.MessageType.ToString(),
                CreatedAt = m.CreatedAt
            }).ToList()
        };
    }
}
