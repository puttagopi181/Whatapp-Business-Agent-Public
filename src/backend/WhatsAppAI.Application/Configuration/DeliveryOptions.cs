namespace WhatsAppAI.Application.Configuration;

public class DeliveryOptions
{
    public const string SectionName = "Delivery";

    public string ServiceAreaLabel { get; set; } = "Hyderabad";

    /// <summary>6-digit pincodes we deliver to.</summary>
    public List<string> ServedPincodes { get; set; } = [];
}
