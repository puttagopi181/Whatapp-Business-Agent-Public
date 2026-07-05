using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

namespace WhatsAppAI.Infrastructure.Services;

public class CategoryService : ICategoryService
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;

    public CategoryService(ApplicationDbContext context, IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
    }

    public async Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        var categories = await _context.ProductCategories
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(cancellationToken);

        var productCounts = await _context.Products
            .Where(p => p.TenantId == tenantId && p.CategoryId != null)
            .GroupBy(p => p.CategoryId)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CategoryId!.Value, x => x.Count, cancellationToken);

        return categories.Select(c => MapToDto(c, productCounts.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<CategoryDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var category = await _context.ProductCategories
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId, cancellationToken);

        if (category is null) return null;

        var count = await _context.Products.CountAsync(
            p => p.TenantId == tenantId && p.CategoryId == id, cancellationToken);

        return MapToDto(category, count);
    }

    public async Task<CategoryDto> CreateAsync(CreateCategoryDto dto, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var now = DateTime.UtcNow;

        var category = new ProductCategory
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = dto.Name.Trim(),
            Description = dto.Description?.Trim(),
            SortOrder = dto.SortOrder,
            IsActive = dto.IsActive,
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.ProductCategories.Add(category);
        await _context.SaveChangesAsync(cancellationToken);
        return MapToDto(category, 0);
    }

    public async Task<CategoryDto?> UpdateAsync(Guid id, UpdateCategoryDto dto, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var category = await _context.ProductCategories
            .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId, cancellationToken);

        if (category is null) return null;

        var oldName = category.Name;
        category.Name = dto.Name.Trim();
        category.Description = dto.Description?.Trim();
        category.SortOrder = dto.SortOrder;
        category.IsActive = dto.IsActive;
        category.UpdatedAt = DateTime.UtcNow;

        // Sync denormalized category text on products
        await _context.Products
            .Where(p => p.TenantId == tenantId && p.CategoryId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Category, category.Name), cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);

        var count = await _context.Products.CountAsync(
            p => p.TenantId == tenantId && p.CategoryId == id, cancellationToken);

        return MapToDto(category, count);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var category = await _context.ProductCategories
            .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId, cancellationToken);

        if (category is null) return false;

        category.IsDeleted = true;
        category.IsActive = false;
        category.UpdatedAt = DateTime.UtcNow;

        await _context.Products
            .Where(p => p.TenantId == tenantId && p.CategoryId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CategoryId, (Guid?)null), cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static CategoryDto MapToDto(ProductCategory c, int productCount) => new()
    {
        Id = c.Id,
        Name = c.Name,
        Description = c.Description,
        SortOrder = c.SortOrder,
        IsActive = c.IsActive,
        ProductCount = productCount
    };
}
