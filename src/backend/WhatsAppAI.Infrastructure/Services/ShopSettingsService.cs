using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WhatsAppAI.Application.Configuration;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

namespace WhatsAppAI.Infrastructure.Services;

public class ShopSettingsService : IShopSettingsService
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly DeliveryOptions _fallback;

    public ShopSettingsService(ApplicationDbContext context, IConfiguration configuration, DeliveryOptions fallback)
    {
        _context = context;
        _configuration = configuration;
        _fallback = fallback;
    }

    public async Task<ShopSettingsDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var entity = await GetOrCreateEntityAsync(cancellationToken);
        return Map(entity);
    }

    public async Task<ShopSettingsDto> UpdateAsync(UpdateShopSettingsDto dto, CancellationToken cancellationToken = default)
    {
        var entity = await GetOrCreateEntityAsync(cancellationToken);
        entity.ServiceAreaLabel = dto.ServiceAreaLabel.Trim();
        entity.ServedPincodesJson = JsonSerializer.Serialize(
            dto.ServedPincodes.Select(NormalizePincode).Where(p => p.Length == 6).Distinct().OrderBy(p => p).ToList());
        entity.LowStockThreshold = dto.LowStockThreshold <= 0 ? 5 : dto.LowStockThreshold;
        entity.OrderCancelWindowMinutes = dto.OrderCancelWindowMinutes <= 0 ? 30 : dto.OrderCancelWindowMinutes;
        entity.ShopAddress = string.IsNullOrWhiteSpace(dto.ShopAddress) ? null : dto.ShopAddress.Trim();
        entity.ShopPhone = string.IsNullOrWhiteSpace(dto.ShopPhone) ? null : dto.ShopPhone.Trim();
        entity.TemplateOrderPacked = string.IsNullOrWhiteSpace(dto.TemplateOrderPacked) ? null : dto.TemplateOrderPacked.Trim();
        entity.TemplateOrderShipped = string.IsNullOrWhiteSpace(dto.TemplateOrderShipped) ? null : dto.TemplateOrderShipped.Trim();
        entity.TemplateOrderDelivered = string.IsNullOrWhiteSpace(dto.TemplateOrderDelivered) ? null : dto.TemplateOrderDelivered.Trim();
        entity.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(cancellationToken);
        return Map(entity);
    }

    internal async Task<ShopSettings> GetOrCreateEntityAsync(CancellationToken cancellationToken)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var entity = await _context.ShopSettings.FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);
        if (entity is not null)
        {
            return entity;
        }

        var now = DateTime.UtcNow;
        entity = new ShopSettings
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ServiceAreaLabel = _fallback.ServiceAreaLabel,
            ServedPincodesJson = JsonSerializer.Serialize(_fallback.ServedPincodes),
            LowStockThreshold = 5,
            OrderCancelWindowMinutes = 30,
            CreatedAt = now,
            UpdatedAt = now
        };
        _context.ShopSettings.Add(entity);
        await _context.SaveChangesAsync(cancellationToken);
        return entity;
    }

    internal static ShopSettingsDto Map(ShopSettings entity) => new()
    {
        ServiceAreaLabel = entity.ServiceAreaLabel,
        ServedPincodes = DeserializePincodes(entity.ServedPincodesJson),
        LowStockThreshold = entity.LowStockThreshold,
        OrderCancelWindowMinutes = entity.OrderCancelWindowMinutes,
        ShopAddress = entity.ShopAddress,
        ShopPhone = entity.ShopPhone,
        TemplateOrderPacked = entity.TemplateOrderPacked,
        TemplateOrderShipped = entity.TemplateOrderShipped,
        TemplateOrderDelivered = entity.TemplateOrderDelivered
    };

    internal static List<string> DeserializePincodes(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static string NormalizePincode(string pincode) =>
        new string(pincode.Where(char.IsDigit).ToArray());
}
