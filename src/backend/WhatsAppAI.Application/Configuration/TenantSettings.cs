namespace WhatsAppAI.Application.Configuration;

using Microsoft.Extensions.Configuration;

public static class TenantSettings
{
    public static Guid GetDefaultTenantId(IConfiguration configuration)
    {
        var tenantIdValue = configuration["Tenant:DefaultId"];
        return Guid.TryParse(tenantIdValue, out var tenantId)
            ? tenantId
            : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }
}
