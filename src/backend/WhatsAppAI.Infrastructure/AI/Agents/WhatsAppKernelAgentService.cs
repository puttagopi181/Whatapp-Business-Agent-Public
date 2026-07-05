using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Application.Models;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.AI;

namespace WhatsAppAI.Infrastructure.AI.Agents;

/// <summary>
/// Agentic Copilot via Semantic Kernel. GiftShop tools are registered on the kernel;
/// function schemas come from [KernelFunction] + [Description] on GiftShopKernelPlugin.
/// The system prompt carries behavior rules only — not a duplicate tool catalog.
/// </summary>
public class WhatsAppKernelAgentService : IWhatsAppAgentService
{
    private const string SystemPrompt = """
        You are the WhatsApp gift shop concierge — warm, concise, and action-oriented.

        RULES:
        • For every shopping request, call one or more of the functions supplied with this request. Function names and when to use them are in those function descriptions — follow them.
        • Never invent products, prices, discounts, stock, delivery areas, or order status.
        • Mirror the customer's words for recipient and occasion (if they said "my mother", say "your mother").
        • Do not tell the customer to browse or search on their own — run the appropriate function and show real results.
        • After functions send product lists, cart summaries, or checkout prompts, add at most one short line — do not repeat the same content.
        • NEVER say you sent, shared, or attached images/videos unless show_product_media or resend_last_search_media actually ran. For any photo/video/image request, call show_product_media — not send_conversational_reply.
        • If the customer asks to see photos again or says they cannot see them, call show_product_media or resend_last_search_media — do not repeat cart or product text.
        """;

    private readonly AIOptions _options;
    private readonly GiftShopAgentContext _context;
    private readonly GiftShopKernelPlugin _plugin;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WhatsAppKernelAgentService> _logger;

    public WhatsAppKernelAgentService(
        AIOptions options,
        GiftShopAgentContext context,
        GiftShopKernelPlugin plugin,
        IHttpClientFactory httpClientFactory,
        ILogger<WhatsAppKernelAgentService> logger)
    {
        _options = options;
        _context = context;
        _plugin = plugin;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public bool IsEnabled => _options.IsConfigured;

    public async Task<WhatsAppAgentResult> RunAsync(
        string customerPhone,
        string userMessage,
        ConversationSessionState session,
        IReadOnlyList<ChatTurn> chatHistory,
        string sessionStateContext,
        string ragConversationContext,
        Guid? conversationId = null,
        bool isFirstContact = false,
        ConversationIntent? classifiedIntent = null,
        CancellationToken cancellationToken = default)
    {
        _context.Bind(customerPhone, session, userMessage, ragConversationContext, conversationId, classifiedIntent: null, isFirstContact);
        var kernel = BuildKernel();
        LogRegisteredTools(kernel);

        var chat = kernel.GetRequiredService<IChatCompletionService>();
        var history = BuildChatHistory(chatHistory, userMessage, isFirstContact);
        var settings = CreateExecutionSettings();
        var response = await InvokeAgentAsync(chat, history, settings, kernel, cancellationToken);

        _logger.LogInformation(
            "Agent turn for {Phone}; tools=[{Tools}], products={Products}",
            customerPhone,
            string.Join(", ", _context.ToolsInvoked),
            _context.ProductsFound);

        if (response is null
            && _context.ToolsInvoked.Count == 0
            && _context.TextMessages.Count == 0)
        {
            _logger.LogWarning("Agent LLM unavailable for {Phone} — no tools or reply produced", customerPhone);
            return new WhatsAppAgentResult
            {
                LlmUnavailable = true,
                Intent = isFirstContact ? "first_contact" : "agent",
                ToolsInvoked = _context.ToolsInvoked.ToList(),
                CartItemCount = _context.Session.Cart.Count
            };
        }

        return BuildAgentResult(isFirstContact, response);
    }

    private WhatsAppAgentResult BuildAgentResult(bool isFirstContact, ChatMessageContent? response)
    {
        var reply = response?.Content?.Trim();
        var textMessages = ConsolidateMessages(_context.TextMessages);
        if (!string.IsNullOrWhiteSpace(reply) && !ShouldSkipAgentReply(reply, textMessages, _context))
        {
            textMessages.Add(reply);
        }

        return new WhatsAppAgentResult
        {
            Intent = isFirstContact ? "first_contact" : "agent",
            TextMessages = ConsolidateMessages(textMessages),
            Images = _context.Images.ToList(),
            Videos = _context.Videos.ToList(),
            ButtonMessages = _context.ButtonMessages.ToList(),
            ListMessages = _context.ListMessages.ToList(),
            ProductsFound = _context.ProductsFound,
            CartItemCount = _context.Session.Cart.Count,
            OrderId = _context.OrderId,
            ToolsInvoked = _context.ToolsInvoked.ToList()
        };
    }

    private static ChatHistory BuildChatHistory(IReadOnlyList<ChatTurn> chatHistory, string userMessage, bool isFirstContact)
    {
        var history = new ChatHistory();
        history.AddSystemMessage(SystemPrompt);

        if (isFirstContact)
        {
            history.AddSystemMessage("TURN CONTEXT: first_contact=true");
        }

        ApplyChatHistory(history, chatHistory, userMessage);
        return history;
    }

    private static OpenAIPromptExecutionSettings CreateExecutionSettings() => new()
    {
        ToolCallBehavior = ToolCallBehavior.AutoInvokeKernelFunctions
    };

    private async Task<ChatMessageContent?> InvokeAgentAsync(
        IChatCompletionService chat,
        ChatHistory history,
        OpenAIPromptExecutionSettings settings,
        Kernel kernel,
        CancellationToken cancellationToken)
    {
        ChatMessageContent? response = null;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                response = await chat.GetChatMessageContentAsync(history, settings, kernel, cancellationToken);
                break;
            }
            catch (Exception ex) when (attempt == 1)
            {
                _logger.LogWarning(ex, "Agent LLM attempt 1 failed; retrying");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Agent LLM attempt {Attempt} failed", attempt);
            }
        }

        return response;
    }

    private void LogRegisteredTools(Kernel kernel)
    {
        var count = kernel.Plugins.SelectMany(p => p).Count();
        _logger.LogInformation(
            "SK kernel registered {Count} GiftShop functions for {Phone}",
            count,
            _context.CustomerPhone);
    }

    private static bool ShouldSkipAgentReply(string reply, List<string> structuredTexts, GiftShopAgentContext context)
    {
        if (MediaRequestHelper.ClaimsMediaWasSent(reply)
            && !context.ToolsInvoked.Contains("show_product_media")
            && !context.ToolsInvoked.Contains("resend_last_search_media")
            && !context.ToolsInvoked.Contains("show_all_last_results_media")
            && context.Images.Count == 0
            && context.Videos.Count == 0)
        {
            return true;
        }

        if (context.ToolsInvoked.Contains("show_product_media")
            && (context.Images.Count > 0 || context.Videos.Count > 0)
            && MediaRequestHelper.ClaimsMediaWasSent(reply))
        {
            return true;
        }

        if (structuredTexts.Count == 0 || context.ToolsInvoked.Count == 0)
        {
            return false;
        }

        return structuredTexts.Any(t =>
            t.Contains('₹') || t.Contains('#') || t.Contains("cart", StringComparison.OrdinalIgnoreCase)
            || t.Contains("Welcome", StringComparison.OrdinalIgnoreCase)
            || t.Contains("gift shop", StringComparison.OrdinalIgnoreCase)
            || t.Contains("checkout", StringComparison.OrdinalIgnoreCase)
            || t.Contains("delivery", StringComparison.OrdinalIgnoreCase));
    }

    private static void ApplyChatHistory(ChatHistory history, IReadOnlyList<ChatTurn> turns, string currentUserMessage)
    {
        foreach (var turn in turns)
        {
            if (string.IsNullOrWhiteSpace(turn.Content))
            {
                continue;
            }

            if (turn.IsFromCustomer)
            {
                history.AddUserMessage(turn.Content);
            }
            else
            {
                history.AddAssistantMessage(turn.Content);
            }
        }

        var trimmedCurrent = currentUserMessage.Trim();
        if (string.IsNullOrWhiteSpace(trimmedCurrent))
        {
            return;
        }

        var last = turns.LastOrDefault();
        if (last is not null
            && last.IsFromCustomer
            && string.Equals(last.Content.Trim(), trimmedCurrent, StringComparison.Ordinal))
        {
            return;
        }

        history.AddUserMessage(trimmedCurrent);
    }

    private static List<string> ConsolidateMessages(IEnumerable<string> messages)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();

        foreach (var message in messages)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                continue;
            }

            var trimmed = message.Trim();
            if (seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }

        return result;
    }

    private Kernel BuildKernel()
    {
        var builder = Kernel.CreateBuilder();
        var endpoint = _options.AzureOpenAI.Endpoint.TrimEnd('/');

        _logger.LogInformation(
            "SK Azure OpenAI chat for {Phone}: {Endpoint}, deployment={Deployment}",
            _context.CustomerPhone,
            endpoint,
            _options.AzureOpenAI.ChatDeployment);

        builder.AddAzureOpenAIChatCompletion(
            deploymentName: _options.AzureOpenAI.ChatDeployment,
            endpoint: endpoint,
            apiKey: _options.ApiKey,
            httpClient: _httpClientFactory.CreateClient(nameof(WhatsAppKernelAgentService)));

        var kernel = builder.Build();
        kernel.Plugins.AddFromObject(_plugin, "GiftShop");
        return kernel;
    }
}
