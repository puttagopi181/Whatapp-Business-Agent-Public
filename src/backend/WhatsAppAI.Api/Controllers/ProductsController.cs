using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

namespace WhatsAppAI.Api.Controllers;

[ApiController]
[Route("api/admin/products")]
[Authorize(Roles = "Admin")]
public class ProductsController : ControllerBase
{
    private readonly IProductService _productService;
    private readonly IImageStorageService _imageStorageService;
    private readonly ApplicationDbContext _dbContext;
    private readonly IEmbeddingService _embeddingService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ProductsController> _logger;

    public ProductsController(
        IProductService productService,
        IImageStorageService imageStorageService,
        ApplicationDbContext dbContext,
        IEmbeddingService embeddingService,
        IConfiguration configuration,
        ILogger<ProductsController> logger)
    {
        _productService = productService;
        _imageStorageService = imageStorageService;
        _dbContext = dbContext;
        _embeddingService = embeddingService;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductDto>>> GetAll(
        [FromQuery] Guid? categoryId,
        CancellationToken cancellationToken)
    {
        var products = await _productService.GetAllAsync(categoryId, cancellationToken);
        return Ok(products);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProductDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var product = await _productService.GetByIdAsync(id, cancellationToken);
        return product is null ? NotFound() : Ok(product);
    }

    [HttpPost]
    public async Task<ActionResult<ProductDto>> Create([FromBody] CreateProductDto dto, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dto.Name))
        {
            return BadRequest(new { error = "Product name is required." });
        }

        try
        {
            var product = await _productService.CreateAsync(dto, cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ProductDto>> Update(Guid id, [FromBody] UpdateProductDto dto, CancellationToken cancellationToken)
    {
        try
        {
            var product = await _productService.UpdateAsync(id, dto, cancellationToken);
            return product is null ? NotFound() : Ok(product);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var deleted = await _productService.DeleteAsync(id, cancellationToken);
        return deleted ? NoContent() : NotFound();
    }

    [HttpPost("index-embeddings")]
    public async Task<ActionResult<object>> IndexEmbeddings(CancellationToken cancellationToken)
    {
        var result = await EmbeddingSeeder.IndexMissingEmbeddingsAsync(
            _dbContext, _embeddingService, _configuration, _logger, cancellationToken);
        return Ok(new { result.Indexed, result.Failed, result.Message });
    }

    [HttpPost("generate-summary")]
    public async Task<ActionResult<GenerateAiSummaryResponseDto>> GenerateSummary(
        [FromBody] GenerateAiSummaryRequestDto request,
        CancellationToken cancellationToken)
    {
        var summary = await _productService.GenerateAiSummaryAsync(request, cancellationToken);
        return Ok(new GenerateAiSummaryResponseDto { Summary = summary });
    }

    [HttpPost("upload-image")]
    [RequestSizeLimit(WhatsAppMediaUploadValidator.MaxImageBytes)]
    public async Task<ActionResult<ImageUploadResponseDto>> UploadImage(IFormFile file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Image file is required." });
        }

        var imageError = WhatsAppMediaUploadValidator.ValidateImage(file.FileName, file.ContentType, file.Length);
        if (imageError is not null)
        {
            return BadRequest(new { error = imageError });
        }

        if (!_imageStorageService.IsConfigured)
        {
            return BadRequest(new { error = "Image storage is not configured. Set Cloudinary credentials in appsettings." });
        }

        await using var stream = file.OpenReadStream();
        var (url, publicId) = await _imageStorageService.UploadImageAsync(stream, file.FileName, cancellationToken);

        return Ok(new ImageUploadResponseDto { Url = url, PublicId = publicId });
    }

    [HttpPost("upload-video")]
    [RequestSizeLimit(WhatsAppMediaUploadValidator.MaxVideoBytes)]
    public async Task<ActionResult<ImageUploadResponseDto>> UploadVideo(IFormFile file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Video file is required." });
        }

        var videoError = WhatsAppMediaUploadValidator.ValidateVideo(file.FileName, file.ContentType, file.Length);
        if (videoError is not null)
        {
            return BadRequest(new { error = videoError });
        }

        if (!_imageStorageService.IsConfigured)
        {
            return BadRequest(new { error = "Media storage is not configured. Set Cloudinary credentials in appsettings." });
        }

        await using var stream = file.OpenReadStream();
        var (url, publicId) = await _imageStorageService.UploadVideoAsync(stream, file.FileName, cancellationToken);

        return Ok(new ImageUploadResponseDto { Url = url, PublicId = publicId });
    }
}
