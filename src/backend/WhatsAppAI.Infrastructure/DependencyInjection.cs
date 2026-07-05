using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WhatsAppAI.Application.Configuration;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.AI;
using WhatsAppAI.Infrastructure.AI.Agents;
using WhatsAppAI.Infrastructure.AI.Rag;
using WhatsAppAI.Infrastructure.Auth;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Services;
using WhatsAppAI.Infrastructure.Storage;
using WhatsAppAI.Infrastructure.Hosting;
using WhatsAppAI.Infrastructure.WhatsApp;

namespace WhatsAppAI.Infrastructure;


public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.UseVector()));

        var aiOptions = configuration.GetSection(AIOptions.SectionName).Get<AIOptions>() ?? new AIOptions();
        services.AddSingleton(aiOptions);

        var whatsAppOptions = configuration.GetSection(WhatsAppOptions.SectionName).Get<WhatsAppOptions>() ?? new WhatsAppOptions();
        services.AddSingleton(whatsAppOptions);

        services.Configure<CloudinaryOptions>(configuration.GetSection(CloudinaryOptions.SectionName));
        services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<CloudinaryOptions>>().Value);
        services.Configure<AdminOptions>(configuration.GetSection(AdminOptions.SectionName));
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<DeliveryOptions>(configuration.GetSection(DeliveryOptions.SectionName));
        services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<DeliveryOptions>>().Value);
        services.Configure<ConversationOptions>(configuration.GetSection(ConversationOptions.SectionName));
        services.AddScoped<IAgentActivityService, AgentActivityService>();
        services.AddScoped<IShopSettingsService, ShopSettingsService>();
        services.AddScoped<IDeliveryAddressParser, DeliveryAddressParserService>();
        services.AddScoped<IDeliveryService, DeliveryService>();
        services.AddScoped<IWebhookDedupService, WebhookDedupService>();
        services.AddScoped<IWhatsAppMessageQueueService, WhatsAppMessageQueueService>();
        services.AddScoped<IOrderNotificationService, OrderNotificationService>();
        services.AddHostedService<WhatsAppMessageBackgroundService>();

        services.AddHttpClient();
        services.AddHttpClient(nameof(AzureOpenAIClient))
            .ConfigureHttpClient(client => client.Timeout = TimeSpan.FromSeconds(120));
        services.AddHttpClient(nameof(WhatsAppKernelAgentService))
            .ConfigureHttpClient(client => client.Timeout = TimeSpan.FromSeconds(180));
        services.AddSingleton<AzureOpenAIClient>();
        services.AddSingleton<IInferenceClient>(sp => sp.GetRequiredService<AzureOpenAIClient>());

        services.AddHttpClient(nameof(MetaWhatsAppClient));
        services.AddSingleton<MetaWhatsAppClient>();

        services.AddScoped<IEmbeddingService, EmbeddingService>();
        services.AddScoped<IProductSearchService, ProductSearchService>();
        services.AddScoped<IAIConversationService, AIConversationService>();
        services.AddScoped<IConversationSessionService, ConversationSessionService>();
        services.AddScoped<IMessageOrchestrator, MessageOrchestrator>();
        services.AddScoped<IWhatsAppService, WhatsAppService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IConversationQueryService, ConversationQueryService>();
        services.AddScoped<IChatContextService, ChatContextService>();
        services.AddScoped<IProductRagService, ProductRagService>();
        services.AddScoped<GiftShopAgentContext>();
        services.AddScoped<GiftShopKernelPlugin>();
        services.AddScoped<IWhatsAppAgentService, WhatsAppKernelAgentService>();
        services.AddScoped<IImageStorageService, CloudinaryImageStorageService>();
        services.AddSingleton<AdminAuthService>();

        return services;
    }
}