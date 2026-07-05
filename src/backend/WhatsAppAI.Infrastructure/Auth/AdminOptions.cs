namespace WhatsAppAI.Infrastructure.Auth;

public class AdminOptions
{
    public const string SectionName = "Admin";

    public string Email { get; set; } = "admin@giftshop.com";
    public string Password { get; set; } = string.Empty;
}

public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Secret { get; set; } = string.Empty;
    public string Issuer { get; set; } = "whatsapp-ai-commerce";
    public string Audience { get; set; } = "whatsapp-ai-commerce-admin";
    public int ExpirationMinutes { get; set; } = 1440;
}
