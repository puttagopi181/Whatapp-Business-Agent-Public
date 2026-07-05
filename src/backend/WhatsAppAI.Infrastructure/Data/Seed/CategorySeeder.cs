using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using WhatsAppAI.Domain.Entities;

namespace WhatsAppAI.Infrastructure.Data.Seed;

public static class CategorySeeder
{
    public static async Task SeedAsync(
        ApplicationDbContext context,
        IConfiguration configuration,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(configuration);

        var distinctCategories = await context.Products
            .Where(p => p.TenantId == tenantId && p.Category != "")
            .Select(p => p.Category)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (distinctCategories.Count == 0)
        {
            return;
        }

        // Include soft-deleted rows: unique index is on (TenantId, Name) regardless of IsDeleted.
        var existingCategories = await context.ProductCategories
            .IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var byName = existingCategories.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        var now = DateTime.UtcNow;
        var sort = existingCategories.Count(c => !c.IsDeleted);
        var changed = false;
        var categoriesToLink = new List<(string Name, ProductCategory Category)>();

        foreach (var name in distinctCategories)
        {
            if (byName.TryGetValue(name, out var existing))
            {
                if (existing.IsDeleted || !existing.IsActive)
                {
                    existing.IsDeleted = false;
                    existing.IsActive = true;
                    existing.UpdatedAt = now;
                    changed = true;
                }

                categoriesToLink.Add((name, existing));
                continue;
            }

            var category = new ProductCategory
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                Name = name,
                SortOrder = sort++,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };

            context.ProductCategories.Add(category);
            byName[name] = category;
            categoriesToLink.Add((name, category));
            changed = true;
        }

        if (changed)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        foreach (var (name, category) in categoriesToLink)
        {
            await context.Products
                .Where(p => p.TenantId == tenantId && p.Category == name && p.CategoryId != category.Id)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(p => p.CategoryId, category.Id),
                    cancellationToken);
        }

        if (changed)
        {
            logger.LogInformation(
                "Synced product categories for tenant {TenantId} ({Count} names processed).",
                tenantId,
                categoriesToLink.Count);
        }
    }
}
