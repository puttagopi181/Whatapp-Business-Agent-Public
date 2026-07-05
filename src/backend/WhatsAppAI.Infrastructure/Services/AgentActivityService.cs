using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

namespace WhatsAppAI.Infrastructure.Services;

public class AgentActivityService : IAgentActivityService
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public AgentActivityService(ApplicationDbContext context, IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
    }

    public async Task LogAsync(AgentActivityEntry entry, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var now = DateTime.UtcNow;

        _context.AgentInteractionLogs.Add(new AgentInteractionLog
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ConversationId = entry.ConversationId,
            CustomerPhoneNumber = entry.CustomerPhoneNumber,
            IncomingMessage = Truncate(entry.IncomingMessage, 500),
            Intent = entry.Intent,
            ToolsInvokedJson = JsonSerializer.Serialize(entry.ToolsInvoked, JsonOptions),
            ProductsFound = entry.ProductsFound,
            CartItemCount = entry.CartItemCount,
            OrderId = entry.OrderId,
            SearchMethod = entry.SearchMethod,
            ResponseMessageCount = entry.ResponseMessageCount,
            CreatedAt = now,
            UpdatedAt = now
        });

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AgentActivityDto>> GetRecentAsync(int limit = 50, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var take = limit <= 0 ? 50 : Math.Min(limit, 200);

        var rows = await _context.AgentInteractionLogs
            .AsNoTracking()
            .Where(l => l.TenantId == tenantId)
            .OrderByDescending(l => l.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

        return rows.Select(Map).ToList();
    }

    private static AgentActivityDto Map(AgentInteractionLog log)
    {
        List<string> tools;
        try
        {
            tools = JsonSerializer.Deserialize<List<string>>(log.ToolsInvokedJson, JsonOptions) ?? [];
        }
        catch
        {
            tools = [];
        }

        return new AgentActivityDto
        {
            Id = log.Id,
            ConversationId = log.ConversationId,
            CustomerPhoneNumber = log.CustomerPhoneNumber,
            IncomingMessage = log.IncomingMessage,
            Intent = log.Intent,
            ToolsInvoked = tools,
            ProductsFound = log.ProductsFound,
            CartItemCount = log.CartItemCount,
            OrderId = log.OrderId,
            SearchMethod = log.SearchMethod,
            ResponseMessageCount = log.ResponseMessageCount,
            CreatedAt = log.CreatedAt
        };
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max];
}
