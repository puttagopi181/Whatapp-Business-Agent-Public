using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using WhatsAppAI.Application.Configuration;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.Data;

namespace WhatsAppAI.Api.Controllers;

[ApiController]
[Route("api/admin/conversations")]
[Authorize(Roles = "Admin")]
public class ConversationsController : ControllerBase
{
    private readonly IConversationQueryService _conversationQueryService;
    private readonly IConversationSessionService _sessionService;
    private readonly ApplicationDbContext _context;
    private readonly ConversationOptions _conversationOptions;

    public ConversationsController(
        IConversationQueryService conversationQueryService,
        IConversationSessionService sessionService,
        ApplicationDbContext context,
        IOptions<ConversationOptions> conversationOptions)
    {
        _conversationQueryService = conversationQueryService;
        _sessionService = sessionService;
        _context = context;
        _conversationOptions = conversationOptions.Value;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ConversationSummaryDto>>> GetAll(CancellationToken cancellationToken)
    {
        return Ok(await _conversationQueryService.GetAllAsync(cancellationToken));
    }

    [HttpGet("testing-tools")]
    public ActionResult<ConversationTestingToolsDto> GetTestingTools()
    {
        return Ok(new ConversationTestingToolsDto
        {
            ClearAllMessagesEnabled = IsClearAllTestingEnabled()
        });
    }

    [HttpPost("testing/clear-all-messages")]
    public async Task<ActionResult<ClearAllTestingMessagesResultDto>> ClearAllMessagesForTesting(
        CancellationToken cancellationToken)
    {
        if (!IsClearAllTestingEnabled())
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = "Clear-all is disabled. Set Conversation__EnableTestingDataReset=true on the API server (Render → Environment)." });
        }

        var result = await _sessionService.ClearAllMessagesForTestingAsync(cancellationToken);
        return Ok(new ClearAllTestingMessagesResultDto
        {
            MessagesDeleted = result.MessagesDeleted,
            ConversationsReset = result.ConversationsReset,
            QueuedMessagesDeleted = result.QueuedMessagesDeleted,
            ProcessedWebhookEntriesDeleted = result.ProcessedWebhookEntriesDeleted,
            Message =
                $"Cleared {result.MessagesDeleted} messages across {result.ConversationsReset} conversations. " +
                "Orders were kept; cart and AI session state reset for everyone."
        });
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ConversationDetailDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await _conversationQueryService.GetByIdAsync(id, cancellationToken);
        return conversation is null ? NotFound() : Ok(conversation);
    }

    [HttpPost("{id:guid}/reset-session")]
    public async Task<IActionResult> ResetSession(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await _context.Conversations.FindAsync([id], cancellationToken);
        if (conversation is null)
        {
            return NotFound();
        }

        await _sessionService.ResetSessionAsync(conversation, cancellationToken);
        return Ok(new { message = "Session cleared — cart, delivery, and AI context window reset for this customer." });
    }

    private bool IsClearAllTestingEnabled() => _conversationOptions.EnableTestingDataReset;
}
