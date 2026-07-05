using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WhatsAppAI.Application.Configuration;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

namespace WhatsAppAI.Infrastructure.Services;

public class OrderService : IOrderService
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly IDeliveryService _delivery;
    private readonly IShopSettingsService _shopSettings;
    private readonly IOrderNotificationService _notifications;
    private readonly IPaymentService _payments;
    private readonly ConversationOptions _conversationOptions;
    private readonly ILogger<OrderService> _logger;

    public OrderService(
        ApplicationDbContext context,
        IConfiguration configuration,
        IDeliveryService delivery,
        IShopSettingsService shopSettings,
        IOrderNotificationService notifications,
        IPaymentService payments,
        IOptions<ConversationOptions> conversationOptions,
        ILogger<OrderService> logger)
    {
        _context = context;
        _configuration = configuration;
        _delivery = delivery;
        _shopSettings = shopSettings;
        _notifications = notifications;
        _payments = payments;
        _conversationOptions = conversationOptions.Value;
        _logger = logger;
    }

    public async Task<OrderDto> CreateOrderFromCartAsync(
        string customerPhoneNumber,
        IReadOnlyList<CartItemState> cartItems,
        DeliveryAddressState delivery,
        string paymentMethod = PaymentMethodHelper.Cod,
        Guid? conversationId = null,
        CancellationToken cancellationToken = default)
    {
        if (cartItems.Count == 0)
        {
            throw new InvalidOperationException("Cart is empty.");
        }

        if (!await _delivery.IsAddressReadyForOrderAsync(delivery, cancellationToken))
        {
            throw new InvalidOperationException("Complete delivery address with a served pincode is required.");
        }

        var normalizedPaymentMethod = NormalizePaymentMethod(paymentMethod);
        var isOnline = normalizedPaymentMethod == PaymentMethodHelper.Razorpay;
        if (isOnline && !_payments.IsConfigured)
        {
            throw new InvalidOperationException("Online payment is not available. Please choose cash on delivery.");
        }

        var pincodeCheck = await _delivery.CheckPincodeAsync(delivery.Pincode, cancellationToken);
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var now = DateTime.UtcNow;

        await using var tx = await _context.Database.BeginTransactionAsync(cancellationToken);

        var productIds = cartItems.Select(c => c.ProductId).Distinct().ToList();
        var products = await _context.Products
            .Where(p => p.TenantId == tenantId && productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        foreach (var item in cartItems)
        {
            if (!products.TryGetValue(item.ProductId, out var product))
            {
                throw new InvalidOperationException($"Product {item.Name} is no longer available.");
            }

            if (product.StockQuantity < item.Quantity)
            {
                throw new InvalidOperationException(
                    $"Only {product.StockQuantity} left in stock for {product.Name}.");
            }
        }

        var deliveryPhone = DeliveryPhoneHelper.NormalizeWhatsAppNumber(delivery.ContactPhone);
        if (!DeliveryPhoneHelper.IsValid(deliveryPhone))
        {
            deliveryPhone = DeliveryPhoneHelper.NormalizeWhatsAppNumber(customerPhoneNumber);
        }

        var order = new Order
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CustomerPhoneNumber = customerPhoneNumber.Trim(),
            RecipientName = delivery.RecipientName.Trim(),
            DeliveryContactPhone = deliveryPhone,
            ConversationId = conversationId,
            Status = isOnline ? OrderStatus.Pending : OrderStatus.Confirmed,
            ShippingAddress = _delivery.FormatShippingAddress(delivery),
            ShippingPincode = pincodeCheck.NormalizedPincode,
            ExpectedDeliveryDate = ParseDeliveryDate(delivery.ExpectedDeliveryDate),
            DeliverySlot = delivery.DeliverySlot,
            ConfirmedAt = isOnline ? null : now,
            CreatedAt = now,
            UpdatedAt = now
        };

        foreach (var item in cartItems)
        {
            var product = products[item.ProductId];
            product.StockQuantity -= item.Quantity;
            product.UpdatedAt = now;

            order.Items.Add(new OrderItem
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                OrderId = order.Id,
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                TotalPrice = item.UnitPrice * item.Quantity,
                PersonalizationNotes = item.PersonalizationNotes,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        order.TotalAmount = order.Items.Sum(i => i.TotalPrice);

        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            OrderId = order.Id,
            Amount = order.TotalAmount,
            PaymentMethod = normalizedPaymentMethod,
            Status = isOnline ? PaymentStatus.Pending : PaymentStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.Orders.Add(order);
        _context.Payments.Add(payment);
        await _context.SaveChangesAsync(cancellationToken);

        if (isOnline)
        {
            var shortId = order.Id.ToString()[..8].ToUpper();
            var linkResult = await _payments.CreatePaymentLinkAsync(
                order.Id,
                order.TotalAmount,
                customerPhoneNumber,
                $"Gift Shop order #{shortId}",
                cancellationToken);

            if (!linkResult.Success || string.IsNullOrWhiteSpace(linkResult.PaymentLink))
            {
                await tx.RollbackAsync(cancellationToken);
                throw new InvalidOperationException(
                    linkResult.ErrorMessage ?? "Could not create payment link. Please choose cash on delivery.");
            }

            payment.PaymentLink = linkResult.PaymentLink;
            payment.ExternalPaymentId = linkResult.ExternalPaymentId;
            payment.Status = PaymentStatus.Processing;
            order.PaymentId = payment.ExternalPaymentId ?? payment.Id.ToString();
            await _context.SaveChangesAsync(cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);

        _logger.LogInformation("Created order {OrderId} for {Phone}, total ₹{Total}", order.Id, customerPhoneNumber, order.TotalAmount);

        var dto = await MapOrderAsync(order.Id, cancellationToken)
            ?? throw new InvalidOperationException("Order was created but could not be loaded.");

        if (!isOnline)
        {
            await _notifications.NotifyOrderConfirmedAsync(dto, cancellationToken);
        }

        return dto;
    }

    public async Task<OrderDto?> CancelRecentOrderAsync(
        string customerPhoneNumber,
        string orderIdPrefix,
        CancellationToken cancellationToken = default)
    {
        var order = await FindOrderByPrefixAsync(customerPhoneNumber, orderIdPrefix, cancellationToken);
        if (order is null)
        {
            return null;
        }

        var settings = await _shopSettings.GetAsync(cancellationToken);
        if (order.Status is OrderStatus.Shipped or OrderStatus.Delivered or OrderStatus.Cancelled)
        {
            throw new InvalidOperationException("This order can no longer be cancelled.");
        }

        var window = TimeSpan.FromMinutes(settings.OrderCancelWindowMinutes);
        if (DateTime.UtcNow - order.CreatedAt > window)
        {
            throw new InvalidOperationException(
                $"Orders can only be cancelled within {settings.OrderCancelWindowMinutes} minutes of placing.");
        }

        await using var tx = await _context.Database.BeginTransactionAsync(cancellationToken);
        var tenantId = order.TenantId;
        var now = DateTime.UtcNow;

        foreach (var item in order.Items)
        {
            var product = await _context.Products
                .FirstOrDefaultAsync(p => p.Id == item.ProductId && p.TenantId == tenantId, cancellationToken);
            if (product is not null)
            {
                product.StockQuantity += item.Quantity;
                product.UpdatedAt = now;
            }
        }

        var previousStatus = order.Status.ToString();
        order.Status = OrderStatus.Cancelled;
        order.CancelledAt = now;
        order.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        var dto = await MapOrderAsync(order.Id, cancellationToken);
        if (dto is not null)
        {
            await _notifications.NotifyStatusChangeAsync(dto, previousStatus, cancellationToken: cancellationToken);
        }

        return dto;
    }

    public async Task<IReadOnlyList<CartItemState>> BuildReorderCartAsync(
        string customerPhoneNumber,
        string orderIdPrefix,
        CancellationToken cancellationToken = default)
    {
        var order = await FindOrderByPrefixAsync(customerPhoneNumber, orderIdPrefix, cancellationToken);
        if (order is null)
        {
            return [];
        }

        var tenantId = order.TenantId;
        var productIds = order.Items.Select(i => i.ProductId).ToList();
        var products = await _context.Products
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && productIds.Contains(p.Id) && p.IsActive)
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var cart = new List<CartItemState>();
        foreach (var item in order.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var product) || product.StockQuantity <= 0)
            {
                continue;
            }

            var qty = Math.Min(item.Quantity, product.StockQuantity);
            cart.Add(new CartItemState
            {
                ProductId = product.Id,
                Name = product.Name,
                Quantity = qty,
                UnitPrice = product.GetEffectivePrice(),
                PersonalizationNotes = item.PersonalizationNotes
            });
        }

        return cart;
    }

    public async Task<IReadOnlyList<OrderDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        var orders = await _context.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Where(o => o.TenantId == tenantId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken);

        return await MapOrdersAsync(orders, cancellationToken);
    }

    public async Task<IReadOnlyList<OrderDto>> GetRecentByPhoneAsync(
        string customerPhoneNumber,
        int limit = 5,
        CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var take = limit <= 0 ? 5 : Math.Min(limit, 10);
        var normalizedPhone = customerPhoneNumber.Trim();

        var orders = await _context.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Where(o => o.TenantId == tenantId && o.CustomerPhoneNumber == normalizedPhone)
            .OrderByDescending(o => o.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

        return await MapOrdersAsync(orders, cancellationToken);
    }

    public async Task<OrderDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await MapOrderAsync(id, cancellationToken);
    }

    public async Task<OrderStatusUpdateResponseDto?> UpdateStatusAsync(
        Guid id,
        UpdateOrderStatusDto dto,
        CancellationToken cancellationToken = default)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        var order = await _context.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, cancellationToken);

        if (order is null)
        {
            return null;
        }

        if (!Enum.TryParse<OrderStatus>(dto.Status, ignoreCase: true, out var newStatus))
        {
            throw new ArgumentException($"Invalid order status: {dto.Status}");
        }

        var previousStatus = order.Status.ToString();
        if (previousStatus.Equals(newStatus.ToString(), StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(dto.Comment)
            && string.IsNullOrWhiteSpace(dto.TrackingId))
        {
            throw new ArgumentException("No changes to apply.");
        }

        if (newStatus == OrderStatus.Shipped
            && previousStatus != OrderStatus.Shipped.ToString()
            && string.IsNullOrWhiteSpace(dto.TrackingId)
            && string.IsNullOrWhiteSpace(order.TrackingId))
        {
            throw new ArgumentException("Tracking ID is required when marking an order as Shipped.");
        }

        if (!string.IsNullOrWhiteSpace(dto.TrackingId))
        {
            order.TrackingId = dto.TrackingId.Trim();
        }

        order.Status = newStatus;
        order.UpdatedAt = DateTime.UtcNow;

        if (newStatus == OrderStatus.Paid)
        {
            order.PaidAt = DateTime.UtcNow;
        }
        else if (newStatus == OrderStatus.Shipped)
        {
            order.ShippedAt = DateTime.UtcNow;
        }
        else if (newStatus == OrderStatus.Delivered)
        {
            order.DeliveredAt = DateTime.UtcNow;
        }

        var statusUpdate = new OrderStatusUpdate
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            OrderId = order.Id,
            PreviousStatus = previousStatus,
            NewStatus = newStatus.ToString(),
            Comment = string.IsNullOrWhiteSpace(dto.Comment) ? null : dto.Comment.Trim(),
            TrackingId = order.TrackingId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _context.OrderStatusUpdates.Add(statusUpdate);
        await _context.SaveChangesAsync(cancellationToken);

        var mapped = await MapOrderAsync(id, cancellationToken);
        if (mapped is null)
        {
            return null;
        }

        OrderNotificationResult? notification = null;
        if (dto.NotifyCustomer
            && (!string.Equals(previousStatus, newStatus.ToString(), StringComparison.OrdinalIgnoreCase)
                || !string.IsNullOrWhiteSpace(dto.Comment)
                || !string.IsNullOrWhiteSpace(dto.TrackingId)))
        {
            notification = await _notifications.NotifyStatusChangeAsync(
                mapped,
                previousStatus,
                new OrderStatusNotificationContext
                {
                    Comment = statusUpdate.Comment,
                    TrackingId = order.TrackingId,
                    NotifyCustomer = true
                },
                cancellationToken);

            statusUpdate.NotificationSent = notification.NotificationSent;
            statusUpdate.NotifiedPhoneNumbers = notification.NotifiedPhoneNumbers;
            statusUpdate.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(cancellationToken);
            mapped = await MapOrderAsync(id, cancellationToken);
        }

        return new OrderStatusUpdateResponseDto
        {
            Order = mapped!,
            NotificationAttempted = notification?.NotificationAttempted ?? false,
            NotificationSent = notification?.NotificationSent ?? false,
            WhatsAppConfigured = notification?.WhatsAppConfigured ?? false,
            NotificationMessage = notification?.Message
        };
    }

    public async Task<ClearAllTestingOrdersResultDto> ClearAllOrdersForTestingAsync(
        CancellationToken cancellationToken = default)
    {
        if (!_conversationOptions.EnableTestingDataReset)
        {
            throw new InvalidOperationException("Testing data reset is disabled in configuration.");
        }

        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var orders = await _context.Orders
            .Include(o => o.Items)
            .Where(o => o.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var stockUnitsRestored = 0;
        var now = DateTime.UtcNow;

        foreach (var order in orders.Where(o => o.Status != OrderStatus.Cancelled))
        {
            foreach (var item in order.Items)
            {
                var product = await _context.Products
                    .FirstOrDefaultAsync(p => p.Id == item.ProductId && p.TenantId == tenantId, cancellationToken);
                if (product is null)
                {
                    continue;
                }

                product.StockQuantity += item.Quantity;
                product.UpdatedAt = now;
                stockUnitsRestored += item.Quantity;
            }
        }

        var orderIds = orders.Select(o => o.Id).ToList();
        if (orderIds.Count > 0)
        {
            await _context.Payments
                .Where(p => orderIds.Contains(p.OrderId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        var deleted = await _context.Orders
            .Where(o => o.TenantId == tenantId)
            .ExecuteDeleteAsync(cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogWarning(
            "Testing reset: deleted {Orders} orders and restored {Stock} stock units",
            deleted,
            stockUnitsRestored);

        return new ClearAllTestingOrdersResultDto
        {
            OrdersDeleted = deleted,
            StockUnitsRestored = stockUnitsRestored,
            Message = $"Deleted {deleted} orders and restored {stockUnitsRestored} units to inventory."
        };
    }

    public async Task<NotifyOrderPlacedResultDto?> NotifyOrderPlacedAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var order = await MapOrderAsync(id, cancellationToken);
        if (order is null)
        {
            return null;
        }

        return await _notifications.NotifyOrderPlacedAsync(order, cancellationToken);
    }

    private async Task<Order?> FindOrderByPrefixAsync(
        string customerPhoneNumber,
        string orderIdPrefix,
        CancellationToken cancellationToken)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);
        var prefix = orderIdPrefix.Trim().ToUpperInvariant();
        var phone = customerPhoneNumber.Trim();

        var orders = await _context.Orders
            .Include(o => o.Items)
            .Where(o => o.TenantId == tenantId && o.CustomerPhoneNumber == phone)
            .OrderByDescending(o => o.CreatedAt)
            .Take(20)
            .ToListAsync(cancellationToken);

        return orders.FirstOrDefault(o => o.Id.ToString()[..8].Equals(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<IReadOnlyList<OrderDto>> MapOrdersAsync(
        List<Order> orders,
        CancellationToken cancellationToken)
    {
        var productIds = orders.SelectMany(o => o.Items).Select(i => i.ProductId).Distinct().ToList();
        var productNames = productIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _context.Products
                .AsNoTracking()
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);

        var orderIds = orders.Select(o => o.Id).ToList();
        var statusUpdates = orderIds.Count == 0
            ? []
            : await _context.OrderStatusUpdates
                .AsNoTracking()
                .Where(u => orderIds.Contains(u.OrderId))
                .OrderByDescending(u => u.CreatedAt)
                .ToListAsync(cancellationToken);

        var updatesByOrder = statusUpdates
            .GroupBy(u => u.OrderId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var paymentsByOrder = orderIds.Count == 0
            ? new Dictionary<Guid, Payment>()
            : await _context.Payments
                .AsNoTracking()
                .Where(p => orderIds.Contains(p.OrderId))
                .GroupBy(p => p.OrderId)
                .ToDictionaryAsync(g => g.Key, g => g.OrderByDescending(p => p.CreatedAt).First(), cancellationToken);

        return orders
            .Select(o => MapToDto(
                o,
                productNames,
                updatesByOrder.GetValueOrDefault(o.Id, []),
                paymentsByOrder.GetValueOrDefault(o.Id)))
            .ToList();
    }

    private async Task<OrderDto?> MapOrderAsync(Guid id, CancellationToken cancellationToken)
    {
        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        var order = await _context.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, cancellationToken);

        if (order is null)
        {
            return null;
        }

        var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();
        var productNames = await _context.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);

        var updates = await _context.OrderStatusUpdates
            .AsNoTracking()
            .Where(u => u.OrderId == id)
            .OrderByDescending(u => u.CreatedAt)
            .ToListAsync(cancellationToken);

        var payment = await _context.Payments
            .AsNoTracking()
            .Where(p => p.OrderId == id)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        return MapToDto(order, productNames, updates, payment);
    }

    private static OrderDto MapToDto(
        Order order,
        Dictionary<Guid, string> productNames,
        List<OrderStatusUpdate> statusUpdates,
        Payment? payment = null) => new()
    {
        Id = order.Id,
        CustomerPhoneNumber = order.CustomerPhoneNumber,
        RecipientName = order.RecipientName,
        DeliveryContactPhone = OrderAddressHelper.ResolveDeliveryContactPhone(
            order.DeliveryContactPhone,
            order.ShippingAddress,
            order.CustomerPhoneNumber),
        Status = order.Status.ToString(),
        TotalAmount = order.TotalAmount,
        PaymentId = order.PaymentId,
        PaymentMethod = payment?.PaymentMethod,
        PaymentLink = payment?.PaymentLink,
        ShippingAddress = order.ShippingAddress,
        ShippingPincode = order.ShippingPincode,
        TrackingId = order.TrackingId,
        ConversationId = order.ConversationId,
        ExpectedDeliveryDate = order.ExpectedDeliveryDate?.ToString("yyyy-MM-dd"),
        DeliverySlot = order.DeliverySlot,
        CreatedAt = order.CreatedAt,
        PaidAt = order.PaidAt,
        ShippedAt = order.ShippedAt,
        DeliveredAt = order.DeliveredAt,
        StatusUpdates = statusUpdates.Select(u => new OrderStatusUpdateDto
        {
            Id = u.Id,
            PreviousStatus = u.PreviousStatus,
            NewStatus = u.NewStatus,
            Comment = u.Comment,
            TrackingId = u.TrackingId,
            NotificationSent = u.NotificationSent,
            NotifiedPhoneNumbers = u.NotifiedPhoneNumbers,
            CreatedAt = u.CreatedAt
        }).ToList(),
        Items = order.Items.Select(i => new OrderItemDto
        {
            ProductId = i.ProductId,
            ProductName = productNames.GetValueOrDefault(i.ProductId, "Unknown"),
            Quantity = i.Quantity,
            UnitPrice = i.UnitPrice,
            TotalPrice = i.TotalPrice,
            PersonalizationNotes = i.PersonalizationNotes
        }).ToList()
    };

    private static DateOnly? ParseDeliveryDate(string? value) =>
        !string.IsNullOrWhiteSpace(value) && DateOnly.TryParse(value, out var date) ? date : null;

    private static string NormalizePaymentMethod(string paymentMethod)
    {
        if (string.Equals(paymentMethod, PaymentMethodHelper.Razorpay, StringComparison.OrdinalIgnoreCase)
            || paymentMethod.Equals("online", StringComparison.OrdinalIgnoreCase))
        {
            return PaymentMethodHelper.Razorpay;
        }

        return PaymentMethodHelper.Cod;
    }
}
