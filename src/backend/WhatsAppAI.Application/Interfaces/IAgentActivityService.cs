using WhatsAppAI.Application.DTOs;

namespace WhatsAppAI.Application.Interfaces;

public interface IAgentActivityService
{
    Task LogAsync(AgentActivityEntry entry, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AgentActivityDto>> GetRecentAsync(int limit = 50, CancellationToken cancellationToken = default);
}

public class AgentActivityEntry
{
    public Guid? ConversationId { get; set; }
    public string CustomerPhoneNumber { get; set; } = string.Empty;
    public string IncomingMessage { get; set; } = string.Empty;
    public string Intent { get; set; } = string.Empty;
    public IReadOnlyList<string> ToolsInvoked { get; set; } = [];
    public int ProductsFound { get; set; }
    public int CartItemCount { get; set; }
    public Guid? OrderId { get; set; }
    public string SearchMethod { get; set; } = string.Empty;
    public int ResponseMessageCount { get; set; }
}

public class AgentActivityDto
{
    public Guid Id { get; set; }
    public Guid? ConversationId { get; set; }
    public string CustomerPhoneNumber { get; set; } = string.Empty;
    public string IncomingMessage { get; set; } = string.Empty;
    public string Intent { get; set; } = string.Empty;
    public List<string> ToolsInvoked { get; set; } = [];
    public int ProductsFound { get; set; }
    public int CartItemCount { get; set; }
    public Guid? OrderId { get; set; }
    public string SearchMethod { get; set; } = string.Empty;
    public int ResponseMessageCount { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class DebugE2EStepResultDto
{
    public string Step { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DebugMessageResultDto Result { get; set; } = new();
}

public class DebugE2EFlowResultDto
{
    public string PhoneNumber { get; set; } = string.Empty;
    public List<DebugE2EStepResultDto> Steps { get; set; } = [];
    public bool Success { get; set; }
    public string? FailureReason { get; set; }
}
