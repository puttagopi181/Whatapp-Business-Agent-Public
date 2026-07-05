using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

namespace WhatsAppAI.Api.Controllers;

[ApiController]
[Route("api/admin/dashboard")]
[Authorize(Roles = "Admin")]
public class DashboardController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly IShopSettingsService _shopSettings;

    public DashboardController(
        ApplicationDbContext context,
        IConfiguration configuration,
        IShopSettingsService shopSettings)
    {
        _context = context;
        _configuration = configuration;
        _shopSettings = shopSettings;
    }

    [HttpGet("stats")]
    public async Task<ActionResult<object>> GetStats(CancellationToken cancellationToken)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var settings = await _shopSettings.GetAsync(cancellationToken);

        var productCount = await _context.Products.CountAsync(p => p.TenantId == tenantId && p.IsActive, cancellationToken);
        var orderCount = await _context.Orders.CountAsync(o => o.TenantId == tenantId, cancellationToken);
        var pendingOrders = await _context.Orders.CountAsync(o => o.TenantId == tenantId && o.Status == Domain.Entities.OrderStatus.Pending, cancellationToken);
        var conversationCount = await _context.Conversations.CountAsync(c => c.TenantId == tenantId, cancellationToken);
        var productsWithEmbeddings = await _context.Products.CountAsync(p => p.TenantId == tenantId && p.Embedding != null, cancellationToken);

        var lowStockProducts = await _context.Products
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive && p.StockQuantity <= settings.LowStockThreshold)
            .OrderBy(p => p.StockQuantity)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Sku,
                p.StockQuantity
            })
            .Take(10)
            .ToListAsync(cancellationToken);

        return Ok(new
        {
            activeProducts = productCount,
            totalOrders = orderCount,
            pendingOrders,
            conversations = conversationCount,
            productsWithEmbeddings,
            lowStockThreshold = settings.LowStockThreshold,
            lowStockProducts
        });
    }
}
