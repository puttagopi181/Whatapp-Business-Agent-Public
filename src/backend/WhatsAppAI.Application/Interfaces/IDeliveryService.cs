using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Application.Interfaces;

public interface IDeliveryService
{
    PincodeCheckResult CheckPincode(string pincode);
    Task<PincodeCheckResult> CheckPincodeAsync(string pincode, CancellationToken cancellationToken = default);
    bool IsAddressReadyForOrder(DeliveryAddressState address);
    Task<bool> IsAddressReadyForOrderAsync(DeliveryAddressState address, CancellationToken cancellationToken = default);
    string FormatShippingAddress(DeliveryAddressState address);
    IReadOnlyList<string> GetServedPincodes();
    string ServiceAreaLabel { get; }
}

public sealed class PincodeCheckResult
{
    public bool IsValidFormat { get; init; }
    public bool IsServed { get; init; }
    public string NormalizedPincode { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}
