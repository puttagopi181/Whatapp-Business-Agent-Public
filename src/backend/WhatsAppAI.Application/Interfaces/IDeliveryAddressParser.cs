namespace WhatsAppAI.Application.Interfaces;

public interface IDeliveryAddressParser
{
    Task<ParsedDeliveryAddress?> ParseAsync(string customerMessage, CancellationToken cancellationToken = default);
}

public sealed record ParsedDeliveryAddress
{
    public string RecipientName { get; init; } = string.Empty;
    public string AddressLine { get; init; } = string.Empty;
    public string City { get; init; } = string.Empty;
    public string Pincode { get; init; } = string.Empty;
    public string? Landmark { get; init; }
    public string ContactPhone { get; init; } = string.Empty;

    public bool HasMinimumFields =>
        !string.IsNullOrWhiteSpace(RecipientName)
        && !string.IsNullOrWhiteSpace(AddressLine)
        && !string.IsNullOrWhiteSpace(City)
        && !string.IsNullOrWhiteSpace(Pincode);
}
