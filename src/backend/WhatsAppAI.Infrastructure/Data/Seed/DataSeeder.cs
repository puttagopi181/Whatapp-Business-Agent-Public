using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace WhatsAppAI.Infrastructure.Data.Seed;

public static class DataSeeder
{
    public static async Task SeedAsync(
        ApplicationDbContext context,
        IConfiguration configuration,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (!configuration.GetValue("Catalog:SeedSampleProducts", false))
        {
            logger.LogInformation("Sample product seeding is disabled (Catalog:SeedSampleProducts = false).");
            return;
        }

        var tenantId = GetDefaultTenantId(configuration);

        var hasProducts = await context.Products
            .AnyAsync(p => p.TenantId == tenantId, cancellationToken);

        if (hasProducts)
        {
            logger.LogInformation("Sample products already seeded for tenant {TenantId}. Skipping.", tenantId);
            return;
        }

        var seedTime = DateTime.UtcNow;
        var products = ProductSeedData.GetProducts(tenantId, seedTime);

        await context.Products.AddRangeAsync(products, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Seeded {Count} sample products for tenant {TenantId}.", products.Count, tenantId);
    }

    public static Guid GetDefaultTenantId(IConfiguration configuration)
    {
        var tenantIdValue = configuration["Tenant:DefaultId"];
        return Guid.TryParse(tenantIdValue, out var tenantId)
            ? tenantId
            : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }
}
