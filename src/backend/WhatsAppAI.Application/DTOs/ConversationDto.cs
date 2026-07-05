namespace WhatsAppAI.Application.DTOs;

public class DebugMessageDto
{
    public string PhoneNumber { get; set; } = "919999999999";
    public string Message { get; set; } = string.Empty;
}

public class DebugMessageResultDto
{
    public string Intent { get; set; } = string.Empty;
    public string SearchMethod { get; set; } = string.Empty;
    public List<string> ResponseMessages { get; set; } = [];
    public List<string> ImageCaptions { get; set; } = [];
    public List<string> VideoCaptions { get; set; } = [];
    public List<string> ButtonBodies { get; set; } = [];
    public List<string> ListBodies { get; set; } = [];
    public List<string> ToolsInvoked { get; set; } = [];
    public int ProductsFound { get; set; }
    public int CartItemCount { get; set; }
}
