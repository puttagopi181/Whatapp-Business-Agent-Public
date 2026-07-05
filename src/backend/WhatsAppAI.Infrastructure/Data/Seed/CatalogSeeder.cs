using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace WhatsAppAI.Infrastructure.Data.Seed;

/// <summary>
/// One-time catalog reset and sample seed toggles.
/// </summary>
public static class CatalogSeeder
{
    private const string ResetMarkerFileName = "catalog-reset.marker";

    public static async Task TryResetCatalogOnceAsync(
        ApplicationDbContext context,
        IConfiguration configuration,
        string contentRootPath,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (!configuration.GetValue("Catalog:ResetCatalogOnce", false))
        {
            return;
        }

        var markerPath = Path.Combine(contentRootPath, ".data", ResetMarkerFileName);
        if (File.Exists(markerPath))
        {
            logger.LogInformation("Catalog reset already completed (marker exists).");
            return;
        }

        var tenantId = DataSeeder.GetDefaultTenantId(configuration);
        var now = DateTime.UtcNow;

        var products = await context.Products
            .IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId && !p.IsDeleted)
            .ToListAsync(cancellationToken);

        foreach (var product in products)
        {
            product.IsDeleted = true;
            product.IsActive = false;
            product.UpdatedAt = now;
        }

        var categories = await context.ProductCategories
            .IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId && !c.IsDeleted)
            .ToListAsync(cancellationToken);

        foreach (var category in categories)
        {
            category.IsDeleted = true;
            category.IsActive = false;
            category.UpdatedAt = now;
        }

        await context.SaveChangesAsync(cancellationToken);

        Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
        await File.WriteAllTextAsync(markerPath, DateTime.UtcNow.ToString("O"), cancellationToken);

        logger.LogInformation(
            "Catalog reset complete for tenant {TenantId}: removed {Products} products and {Categories} categories.",
            tenantId, products.Count, categories.Count);
    }
}
