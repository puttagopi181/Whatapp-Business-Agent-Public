using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using WhatsAppAI.Application.Configuration;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.WhatsApp;

namespace WhatsAppAI.Api.Controllers;

[ApiController]
[Route("api/admin/orders")]
[Authorize(Roles = "Admin")]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;
    private readonly IWhatsAppService _whatsApp;
    private readonly WhatsAppOptions _whatsAppOptions;
    private readonly ConversationOptions _conversationOptions;

    public OrdersController(
        IOrderService orderService,
        IWhatsAppService whatsApp,
        WhatsAppOptions whatsAppOptions,
        IOptions<ConversationOptions> conversationOptions)
    {
        _orderService = orderService;
        _whatsApp = whatsApp;
        _whatsAppOptions = whatsAppOptions;
        _conversationOptions = conversationOptions.Value;
    }

    [HttpGet("testing-tools")]
    public ActionResult<OrderTestingToolsDto> GetTestingTools()
    {
        return Ok(new OrderTestingToolsDto
        {
            ClearAllOrdersEnabled = IsTestingResetEnabled(),
            WhatsAppConfigured = _whatsApp.IsConfigured,
            WhatsAppStatusHint = _whatsAppOptions.GetNotConfiguredHint()
        });
    }

    [HttpPost("testing/clear-all")]
    public async Task<ActionResult<ClearAllTestingOrdersResultDto>> ClearAllOrdersForTesting(
        CancellationToken cancellationToken)
    {
        if (!IsTestingResetEnabled())
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = "Clear-all orders is disabled. Set Conversation__EnableTestingDataReset=true on the API server (Render → Environment)." });
        }

        try
        {
            var result = await _orderService.ClearAllOrdersForTestingAsync(cancellationToken);
            return Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<OrderDto>>> GetAll(CancellationToken cancellationToken)
    {
        var orders = await _orderService.GetAllAsync(cancellationToken);
        return Ok(orders);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrderDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var order = await _orderService.GetByIdAsync(id, cancellationToken);
        return order is null ? NotFound() : Ok(order);
    }

    [HttpPatch("{id:guid}/status")]
    public async Task<ActionResult<OrderStatusUpdateResponseDto>> UpdateStatus(
        Guid id,
        [FromBody] UpdateOrderStatusDto dto,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _orderService.UpdateStatusAsync(id, dto, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("{id:guid}/notify-placed")]
    public async Task<ActionResult<NotifyOrderPlacedResultDto>> NotifyOrderPlaced(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _orderService.NotifyOrderPlacedAsync(id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("{id:guid}/invoice")]
    public async Task<IActionResult> GetInvoice(Guid id, CancellationToken cancellationToken)
    {
        var order = await _orderService.GetByIdAsync(id, cancellationToken);
        if (order is null)
        {
            return NotFound();
        }

        return Content(OrderSummaryFormatter.FormatInvoiceHtml(order), "text/html");
    }

    private bool IsTestingResetEnabled() => _conversationOptions.EnableTestingDataReset;
}
