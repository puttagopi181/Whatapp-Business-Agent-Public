namespace WhatsAppAI.Application.DTOs;

public class CategoryDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; }
    public int ProductCount { get; set; }
}

public class CreateCategoryDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public class UpdateCategoryDto : CreateCategoryDto
{
}

public class ConversationSummaryDto
{
    public Guid Id { get; set; }
    public string CustomerPhoneNumber { get; set; } = string.Empty;
    public DateTime LastMessageAt { get; set; }
    public int MessageCount { get; set; }
}

public class ConversationMessageDto
{
    public Guid Id { get; set; }
    public string SenderPhoneNumber { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public bool IsFromCustomer { get; set; }
    public string MessageType { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class ConversationDetailDto
{
    public Guid Id { get; set; }
    public string CustomerPhoneNumber { get; set; } = string.Empty;
    public DateTime LastMessageAt { get; set; }
    public List<ConversationMessageDto> Messages { get; set; } = new();
    public List<OrderSummaryDto> Orders { get; set; } = new();
}

public class OrderSummaryDto
{
    public Guid Id { get; set; }
    public string Status { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ChatTurnDto
{
    public bool IsFromCustomer { get; set; }
    public string Content { get; set; } = string.Empty;
}

public class ConversationTestingToolsDto
{
    public bool ClearAllMessagesEnabled { get; set; }
}

public class ClearAllTestingMessagesResultDto
{
    public int MessagesDeleted { get; set; }
    public int ConversationsReset { get; set; }
    public int QueuedMessagesDeleted { get; set; }
    public int ProcessedWebhookEntriesDeleted { get; set; }
    public string Message { get; set; } = string.Empty;
}
