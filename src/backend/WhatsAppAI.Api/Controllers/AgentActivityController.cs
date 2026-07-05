using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WhatsAppAI.Application.Interfaces;

namespace WhatsAppAI.Api.Controllers;

[ApiController]
[Route("api/admin/agent-activity")]
[Authorize(Roles = "Admin")]
public class AgentActivityController : ControllerBase
{
    private readonly IAgentActivityService _agentActivity;

    public AgentActivityController(IAgentActivityService agentActivity)
    {
        _agentActivity = agentActivity;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AgentActivityDto>>> GetRecent(
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        return Ok(await _agentActivity.GetRecentAsync(limit, cancellationToken));
    }
}
