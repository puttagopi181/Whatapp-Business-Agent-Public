using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Application.Interfaces;

public interface IProductService
{
    Task<IReadOnlyList<ProductDto>> GetAllAsync(Guid? categoryId = null, CancellationToken cancellationToken = default);
    Task<ProductDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<ProductDto> CreateAsync(CreateProductDto dto, CancellationToken cancellationToken = default);
    Task<ProductDto?> UpdateAsync(Guid id, UpdateProductDto dto, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task<string> GenerateAiSummaryAsync(GenerateAiSummaryRequestDto request, CancellationToken cancellationToken = default);
    Task RegenerateEmbeddingAsync(Product product, CancellationToken cancellationToken = default);
}

public interface IOrderService
{
    Task<OrderDto> CreateOrderFromCartAsync(
        string customerPhoneNumber,
        IReadOnlyList<CartItemState> cartItems,
        DeliveryAddressState delivery,
        string paymentMethod = PaymentMethodHelper.Cod,
        Guid? conversationId = null,
        CancellationToken cancellationToken = default);

    Task<OrderDto?> CancelRecentOrderAsync(string customerPhoneNumber, string orderIdPrefix, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CartItemState>> BuildReorderCartAsync(string customerPhoneNumber, string orderIdPrefix, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OrderDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OrderDto>> GetRecentByPhoneAsync(string customerPhoneNumber, int limit = 5, CancellationToken cancellationToken = default);
    Task<OrderDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<OrderStatusUpdateResponseDto?> UpdateStatusAsync(Guid id, UpdateOrderStatusDto dto, CancellationToken cancellationToken = default);

    Task<NotifyOrderPlacedResultDto?> NotifyOrderPlacedAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ClearAllTestingOrdersResultDto> ClearAllOrdersForTestingAsync(CancellationToken cancellationToken = default);
}
