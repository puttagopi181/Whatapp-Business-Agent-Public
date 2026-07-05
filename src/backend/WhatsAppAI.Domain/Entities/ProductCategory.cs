namespace WhatsAppAI.Domain.Entities;

/// <summary>
/// Shop category for organizing products (per tenant).
/// </summary>
public class ProductCategory : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
