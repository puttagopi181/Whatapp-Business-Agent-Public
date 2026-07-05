using WhatsAppAI.Application.DTOs;

namespace WhatsAppAI.Application.Interfaces;

public interface IShopSettingsService
{
    Task<ShopSettingsDto> GetAsync(CancellationToken cancellationToken = default);
    Task<ShopSettingsDto> UpdateAsync(UpdateShopSettingsDto dto, CancellationToken cancellationToken = default);
}

public interface IWebhookDedupService
{
    Task<bool> TryMarkProcessedAsync(string messageId, CancellationToken cancellationToken = default);
}

public class OrderStatusNotificationContext
{
    public string? Comment { get; set; }
    public string? TrackingId { get; set; }
    public bool NotifyCustomer { get; set; } = true;
}

public class OrderNotificationResult
{
    public bool NotificationAttempted { get; set; }
    public bool NotificationSent { get; set; }
    public bool WhatsAppConfigured { get; set; }
    public string? NotifiedPhoneNumbers { get; set; }
    public string? Message { get; set; }
}

public interface IOrderNotificationService
{
    Task<OrderNotificationResult> NotifyStatusChangeAsync(
        OrderDto order,
        string previousStatus,
        OrderStatusNotificationContext? context = null,
        CancellationToken cancellationToken = default);

    Task<NotifyOrderPlacedResultDto> NotifyOrderPlacedAsync(
        OrderDto order,
        CancellationToken cancellationToken = default);

    Task NotifyOrderConfirmedAsync(OrderDto order, CancellationToken cancellationToken = default);
}
