using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.AI;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

namespace WhatsAppAI.Api.Controllers;

[ApiController]
[Route("api/debug")]
public class DebugController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IProductSearchService _productSearchService;
    private readonly IEmbeddingService _embeddingService;
    private readonly IMessageOrchestrator _messageOrchestrator;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;

    public DebugController(
        ApplicationDbContext context,
        IProductSearchService productSearchService,
        IEmbeddingService embeddingService,
        IMessageOrchestrator messageOrchestrator,
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        _context = context;
        _productSearchService = productSearchService;
        _embeddingService = embeddingService;
        _messageOrchestrator = messageOrchestrator;
        _configuration = configuration;
        _environment = environment;
    }

    [HttpGet("products")]
    public async Task<ActionResult<IReadOnlyList<ProductDto>>> GetProducts(CancellationToken cancellationToken)
    {
        if (!IsDevelopmentEnvironment())
        {
            return NotFound();
        }

        var tenantId = DataSeeder.GetDefaultTenantId(_configuration);

        var products = await _context.Products
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive)
            .OrderBy(p => p.Category)
            .ThenBy(p => p.Name)
            .Select(p => new ProductDto
            {
                Id = p.Id,
                Name = p.Name,
                Description = p.Description,
                Category = p.Category,
                Tags = p.Tags,
                Price = p.Price,
                StockQuantity = p.StockQuantity,
                ImageUrl = p.ImageUrl,
                IsActive = p.IsActive,
                CreatedAt = p.CreatedAt,
                UpdatedAt = p.UpdatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(products);
    }

    [HttpPost("search")]
    public async Task<ActionResult<SearchResultsDto>> SearchProducts(
        [FromBody] SearchProductsDto request,
        CancellationToken cancellationToken)
    {
        if (!IsDevelopmentEnvironment())
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(request.Query))
        {
            return BadRequest(new { error = "Query is required." });
        }

        var (products, searchMethod) = await _productSearchService.SearchByCriteriaAsync(
            request.Query,
            request.MaxPrice,
            request.Category,
            request.Limit);

        return Ok(new SearchResultsDto
        {
            Products = products.Select(MapToDto).ToList(),
            TotalCount = products.Count,
            SearchMethod = searchMethod
        });
    }

    [HttpPost("embeddings/regenerate")]
    public async Task<ActionResult<object>> RegenerateEmbeddings(CancellationToken cancellationToken)
    {
        if (!IsDevelopmentEnvironment())
        {
            return NotFound();
        }

        var options = _configuration.GetSection(AIOptions.SectionName).Get<AIOptions>() ?? new AIOptions();
        if (!options.IsConfigured)
        {
            return BadRequest(new { error = "Configure AI:ApiKey and AI:AzureOpenAI before generating embeddings." });
        }

        var productsWithoutEmbeddings = await _context.Products
            .Where(p => p.Embedding == null && p.IsActive)
            .ToListAsync(cancellationToken);

        foreach (var product in productsWithoutEmbeddings)
        {
            product.Embedding = await _embeddingService.GenerateProductEmbeddingAsync(product);
            product.UpdatedAt = DateTime.UtcNow;
        }

        if (productsWithoutEmbeddings.Count > 0)
        {
            await _context.SaveChangesAsync(cancellationToken);
        }

        var totalWithEmbeddings = await _context.Products
            .CountAsync(p => p.IsActive && p.Embedding != null, cancellationToken);

        return Ok(new
        {
            generated = productsWithoutEmbeddings.Count,
            totalWithEmbeddings
        });
    }

    [HttpPost("ai-ping")]
    public async Task<ActionResult<object>> PingAi(CancellationToken cancellationToken)
    {
        if (!IsDevelopmentEnvironment())
        {
            return NotFound();
        }

        var options = _configuration.GetSection(AIOptions.SectionName).Get<AIOptions>() ?? new AIOptions();
        if (!options.IsConfigured)
        {
            return BadRequest(new { error = "AI:ApiKey is not configured." });
        }

        string? directChatPreview = null;
        string? directChatError = null;
        try
        {
            var inferenceClient = HttpContext.RequestServices.GetService<IInferenceClient>();
            if (inferenceClient is not null)
            {
                directChatPreview = await inferenceClient.ChatCompleteAsync(
                    "You are a test assistant.",
                    "Reply with exactly: pong",
                    cancellationToken,
                    maxTokens: 16);
            }
        }
        catch (Exception ex)
        {
            directChatError = ex.Message;
        }

        var result = await _messageOrchestrator.ProcessIncomingMessageAsync(
            "919999999999",
            "Hi",
            sendWhatsAppResponses: false,
            cancellationToken);

        return Ok(new
        {
            configured = true,
            model = options.Model,
            skDeployment = options.GetSkChatModelId(),
            azureEndpoint = options.AzureOpenAI.Endpoint,
            azureChatDeployment = options.AzureOpenAI.ChatDeployment,
            azureEmbeddingDeployment = options.AzureOpenAI.EmbeddingDeployment,
            intent = result.Intent,
            toolsInvoked = result.ToolsInvoked,
            responsePreview = result.ResponseMessages.FirstOrDefault()?.Length > 120
                ? result.ResponseMessages.First()[..120] + "…"
                : result.ResponseMessages.FirstOrDefault(),
            productsFound = result.ProductsFound,
            ok = result.Intent is not "llm_unavailable" && result.ToolsInvoked.Count > 0,
            directChatPreview,
            directChatError
        });
    }

    [HttpPost("message")]
    public async Task<ActionResult<DebugMessageResultDto>> SimulateMessage(
        [FromBody] DebugMessageDto request,
        CancellationToken cancellationToken)
    {
        if (!IsDevelopmentEnvironment())
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(request.Message))
        {
            return BadRequest(new { error = "Message is required." });
        }

        var phone = string.IsNullOrWhiteSpace(request.PhoneNumber)
            ? "919999999999"
            : request.PhoneNumber;

        var result = await _messageOrchestrator.ProcessIncomingMessageAsync(
            phone,
            request.Message,
            sendWhatsAppResponses: false,
            cancellationToken);

        return Ok(MapDebugResult(result));
    }

    [HttpPost("e2e-flow")]
    public async Task<ActionResult<DebugE2EFlowResultDto>> RunE2EFlow(
        [FromBody] DebugMessageDto? request,
        CancellationToken cancellationToken)
    {
        if (!IsDevelopmentEnvironment())
        {
            return NotFound();
        }

        var phone = string.IsNullOrWhiteSpace(request?.PhoneNumber)
            ? $"919{DateTime.UtcNow:MMddHHmmss}"
            : request!.PhoneNumber;

        var steps = new List<(string Step, string Message)>
        {
            ("greeting", "Hi"),
            ("catalog", "what are all the products we have"),
            ("add_to_cart", "add 1"),
            ("view_cart", "cart"),
            ("checkout_attempt", "confirm"),
            ("delivery", "Name: Gopi, Address: 12 MG Road Banjara Hills, City: Hyderabad, Pincode: 500032"),
            ("confirm_order", "confirm")
        };

        var flow = new DebugE2EFlowResultDto { PhoneNumber = phone };

        foreach (var (step, message) in steps)
        {
            var result = await _messageOrchestrator.ProcessIncomingMessageAsync(
                phone, message, sendWhatsAppResponses: false, cancellationToken);

            flow.Steps.Add(new DebugE2EStepResultDto
            {
                Step = step,
                Message = message,
                Result = MapDebugResult(result)
            });

            if (step == "checkout_attempt" && result.ResponseMessages.Any(r => r.Contains("delivery", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (step == "confirm_order" && result.OrderId.HasValue)
            {
                flow.Success = true;
                break;
            }

            if (step == "confirm_order")
            {
                flow.FailureReason = "Order was not created on final confirm step.";
                break;
            }
        }

        if (!flow.Success && flow.FailureReason is null)
        {
            flow.FailureReason = "E2E flow did not reach a confirmed order.";
        }

        return Ok(flow);
    }

    private static DebugMessageResultDto MapDebugResult(MessageOrchestratorResult result) => new()
    {
        Intent = result.Intent,
        SearchMethod = result.SearchMethod,
        ResponseMessages = result.ResponseMessages,
        ImageCaptions = result.Images.Select(i => i.Caption).ToList(),
        VideoCaptions = result.Videos.Select(v => v.Caption).ToList(),
        ButtonBodies = result.ButtonMessages.Select(b => b.Body).ToList(),
        ListBodies = result.ListMessages.Select(l => l.Body).ToList(),
        ToolsInvoked = result.ToolsInvoked,
        ProductsFound = result.ProductsFound,
        CartItemCount = result.CartItemCount
    };

    private static ProductDto MapToDto(Domain.Entities.Product product) => new()
    {
        Id = product.Id,
        Name = product.Name,
        Description = product.Description,
        Category = product.Category,
        Tags = product.Tags,
        Price = product.Price,
        StockQuantity = product.StockQuantity,
        ImageUrl = product.ImageUrl,
        IsActive = product.IsActive,
        CreatedAt = product.CreatedAt,
        UpdatedAt = product.UpdatedAt
    };

    private bool IsDevelopmentEnvironment() => _environment.IsDevelopment();
}
