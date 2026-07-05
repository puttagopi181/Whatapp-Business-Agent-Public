using WhatsAppAI.Application.Services;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Infrastructure.Services;

public class DeliveryService : IDeliveryService
{
    private readonly IShopSettingsService _shopSettings;

    public DeliveryService(IShopSettingsService shopSettings)
    {
        _shopSettings = shopSettings;
    }

    public async Task<PincodeCheckResult> CheckPincodeAsync(string pincode, CancellationToken cancellationToken = default)
    {
        var settings = await _shopSettings.GetAsync(cancellationToken);
        var normalized = NormalizePincode(pincode);
        if (normalized.Length != 6)
        {
            return new PincodeCheckResult
            {
                IsValidFormat = false,
                IsServed = false,
                NormalizedPincode = normalized,
                Message = "Please share a valid 6-digit Indian pincode."
            };
        }

        var served = settings.ServedPincodes.Count == 0 || settings.ServedPincodes.Contains(normalized);
        return new PincodeCheckResult
        {
            IsValidFormat = true,
            IsServed = served,
            NormalizedPincode = normalized,
            Message = served
                ? $"Great — we deliver to {normalized} in {settings.ServiceAreaLabel}."
                : $"Sorry, we don't deliver to pincode {normalized}. We currently serve: {string.Join(", ", settings.ServedPincodes)}."
        };
    }

    public PincodeCheckResult CheckPincode(string pincode) =>
        CheckPincodeAsync(pincode).GetAwaiter().GetResult();

    public async Task<bool> IsAddressReadyForOrderAsync(DeliveryAddressState address, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(address.RecipientName)
            || string.IsNullOrWhiteSpace(address.AddressLine)
            || string.IsNullOrWhiteSpace(address.City)
            || string.IsNullOrWhiteSpace(address.ContactPhone))
        {
            return false;
        }

        if (!DeliveryPhoneHelper.IsValid(DeliveryPhoneHelper.NormalizeWhatsAppNumber(address.ContactPhone)))
        {
            return false;
        }

        var check = await CheckPincodeAsync(address.Pincode, cancellationToken);
        return check.IsValidFormat && check.IsServed;
    }

    public bool IsAddressReadyForOrder(DeliveryAddressState address) =>
        IsAddressReadyForOrderAsync(address).GetAwaiter().GetResult();

    public string FormatShippingAddress(DeliveryAddressState address)
    {
        var lines = new List<string>
        {
            address.RecipientName.Trim(),
            address.AddressLine.Trim()
        };

        if (!string.IsNullOrWhiteSpace(address.Landmark))
        {
            lines.Add($"Landmark: {address.Landmark.Trim()}");
        }

        var cityLine = $"{address.City.Trim()}, {NormalizePincode(address.Pincode)}";
        if (!string.IsNullOrWhiteSpace(address.ExpectedDeliveryDate))
        {
            cityLine += $" | Delivery: {address.ExpectedDeliveryDate}";
            if (!string.IsNullOrWhiteSpace(address.DeliverySlot))
            {
                cityLine += $" ({address.DeliverySlot})";
            }
        }

        lines.Add(cityLine);

        if (!string.IsNullOrWhiteSpace(address.ContactPhone))
        {
            lines.Add($"Phone: {DeliveryPhoneHelper.FormatForDisplay(DeliveryPhoneHelper.NormalizeWhatsAppNumber(address.ContactPhone))}");
        }

        return string.Join("\n", lines);
    }

    public async Task<IReadOnlyList<string>> GetServedPincodesAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _shopSettings.GetAsync(cancellationToken);
        return settings.ServedPincodes;
    }

    public IReadOnlyList<string> GetServedPincodes() =>
        GetServedPincodesAsync().GetAwaiter().GetResult();

    public async Task<string> GetServiceAreaLabelAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _shopSettings.GetAsync(cancellationToken);
        return settings.ServiceAreaLabel;
    }

    public string ServiceAreaLabel => GetServiceAreaLabelAsync().GetAwaiter().GetResult();

    private static string NormalizePincode(string pincode) =>
        new string(pincode.Where(char.IsDigit).ToArray());
}
