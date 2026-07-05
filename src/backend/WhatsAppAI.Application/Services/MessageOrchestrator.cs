using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WhatsAppAI.Application.Configuration;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Application.Services;

public class MessageOrchestrator : IMessageOrchestrator
{
    private readonly IConversationSessionService _sessionService;
    private readonly IWhatsAppService _whatsAppService;
    private readonly IChatContextService _chatContextService;
    private readonly IOrderService _orderService;
    private readonly IDeliveryService _deliveryService;
    private readonly IWhatsAppAgentService _agentService;
    private readonly IAgentActivityService _agentActivity;
    private readonly IShopSettingsService _shopSettings;
    private readonly IConfiguration _configuration;
    private readonly ConversationOptions _conversationOptions;
    private readonly ILogger<MessageOrchestrator> _logger;

    public MessageOrchestrator(
        IConversationSessionService sessionService,
        IWhatsAppService whatsAppService,
        IChatContextService chatContextService,
        IOrderService orderService,
        IDeliveryService deliveryService,
        IWhatsAppAgentService agentService,
        IAgentActivityService agentActivity,
        IShopSettingsService shopSettings,
        IConfiguration configuration,
        IOptions<ConversationOptions> conversationOptions,
        ILogger<MessageOrchestrator> logger)
    {
        _sessionService = sessionService;
        _whatsAppService = whatsAppService;
        _chatContextService = chatContextService;
        _orderService = orderService;
        _deliveryService = deliveryService;
        _agentService = agentService;
        _agentActivity = agentActivity;
        _shopSettings = shopSettings;
        _configuration = configuration;
        _conversationOptions = conversationOptions.Value;
        _logger = logger;
    }

    public async Task<MessageOrchestratorResult> ProcessIncomingMessageAsync(
        string customerPhoneNumber,
        string messageText,
        bool sendWhatsAppResponses = true,
        CancellationToken cancellationToken = default)
    {
        var tenantId = TenantSettings.GetDefaultTenantId(_configuration);
        var conversation = await _sessionService.GetOrCreateConversationAsync(
            customerPhoneNumber,
            tenantId,
            cancellationToken);

        var idleBeforeMessage = DateTime.UtcNow - conversation.LastMessageAt;

        await _sessionService.AddMessageAsync(
            conversation,
            customerPhoneNumber,
            messageText,
            isFromCustomer: true,
            cancellationToken: cancellationToken);

        messageText = messageText.Trim();

        if (await _sessionService.TryResetExpiredSessionAsync(conversation, idleBeforeMessage, cancellationToken))
        {
            _logger.LogInformation("Expired session reset for {Phone}", customerPhoneNumber);
        }

        var session = await _sessionService.GetSessionStateAsync(conversation, cancellationToken);
        var chatContext = await _chatContextService.BuildPromptContextAsync(conversation.Id, cancellationToken);

        var customerMessageCount = await _sessionService.GetCustomerMessageCountSinceContextAsync(
            conversation, cancellationToken);
        var isFirstContact = customerMessageCount == 1;

        var chatTurns = await _chatContextService.GetSessionMessagesAsync(conversation.Id, cancellationToken);

        _logger.LogInformation(
            "Agent turn for {Phone} (firstContact={FirstContact}): {Preview}",
            customerPhoneNumber,
            isFirstContact,
            messageText.Length > 80 ? messageText[..80] + "…" : messageText);

        if (!_agentService.IsEnabled)
        {
            _logger.LogWarning("SK agent disabled (AI not configured) for {Phone}", customerPhoneNumber);
            return await RunLlmUnavailableAsync(
                customerPhoneNumber, conversation, messageText, sendWhatsAppResponses, session, cancellationToken);
        }

        try
        {
            return await RunAgentAsync(
                customerPhoneNumber, conversation, messageText, session,
                chatTurns, chatContext, isFirstContact,
                sendWhatsAppResponses, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Order agent threw for {Phone}", customerPhoneNumber);
            return await RunLlmUnavailableAsync(
                customerPhoneNumber, conversation, messageText, sendWhatsAppResponses, session, cancellationToken);
        }
    }

    private const string LlmUnavailableMessage =
        "We're having trouble connecting to our AI assistant right now. Please try again in a moment.";

    private async Task<MessageOrchestratorResult> RunLlmUnavailableAsync(
        string customerPhoneNumber,
        Conversation conversation,
        string messageText,
        bool sendWhatsAppResponses,
        ConversationSessionState session,
        CancellationToken cancellationToken,
        string? fallbackMessage = null)
    {
        var result = new MessageOrchestratorResult
        {
            Intent = "llm_unavailable",
            ResponseMessages = [fallbackMessage ?? LlmUnavailableMessage]
        };

        await LogActivityAsync(conversation, messageText, result, cancellationToken);

        if (sendWhatsAppResponses)
        {
            await SendAllResponsesAsync(
                customerPhoneNumber,
                conversation,
                result.ResponseMessages,
                [],
                [],
                session,
                cancellationToken,
                appendResetHint: false);
        }

        return result;
    }

    private async Task<MessageOrchestratorResult> RunAgentAsync(
        string customerPhoneNumber,
        Conversation conversation,
        string messageText,
        ConversationSessionState session,
        IReadOnlyList<Application.Models.ChatTurn> chatHistory,
        string ragConversationContext,
        bool isFirstContact,
        bool sendWhatsAppResponses,
        CancellationToken cancellationToken)
    {
        var agentResult = await _agentService.RunAsync(
            customerPhoneNumber, messageText, session,
            chatHistory, sessionStateContext: string.Empty, ragConversationContext,
            conversation.Id, isFirstContact,
            classifiedIntent: null, cancellationToken);

        if (agentResult.LlmUnavailable)
        {
            _logger.LogWarning("SK agent reported LLM unavailable for {Phone}", customerPhoneNumber);
            return await RunLlmUnavailableAsync(
                customerPhoneNumber, conversation, messageText, sendWhatsAppResponses, session, cancellationToken);
        }

        _logger.LogInformation(
            "Order agent {Phone}: tools=[{Tools}], products={Products}, cart={Cart}",
            customerPhoneNumber,
            string.Join(", ", agentResult.ToolsInvoked),
            agentResult.ProductsFound,
            session.Cart.Count);

        await _sessionService.SaveSessionStateAsync(conversation, session, cancellationToken);

        var result = new MessageOrchestratorResult
        {
            Intent = agentResult.Intent,
            ResponseMessages = agentResult.TextMessages,
            Images = agentResult.Images,
            Videos = agentResult.Videos,
            ButtonMessages = agentResult.ButtonMessages,
            ListMessages = agentResult.ListMessages,
            ToolsInvoked = agentResult.ToolsInvoked,
            ProductsFound = agentResult.ProductsFound,
            CartItemCount = session.Cart.Count,
            OrderId = agentResult.OrderId
        };

        await LogActivityAsync(conversation, messageText, result, cancellationToken);

        if (agentResult.OrderId.HasValue)
        {
            var order = await _orderService.GetByIdAsync(agentResult.OrderId.Value, cancellationToken);
            if (order is not null)
            {
                var confirmationText = OrderSummaryFormatter.FormatWhatsAppConfirmation(order);
                await _sessionService.AddMessageAsync(
                    conversation, "system", confirmationText, isFromCustomer: false, cancellationToken: cancellationToken);
            }
        }

        if (sendWhatsAppResponses)
        {
            var outbound = ConsolidateOutboundMessages(agentResult.TextMessages);
            await TryAppendShopContactAsync(outbound, agentResult.ToolsInvoked, cancellationToken);
            await SendAllResponsesAsync(
                customerPhoneNumber, conversation,
                outbound,
                agentResult.Images, agentResult.Videos,
                session,
                cancellationToken,
                appendResetHint: ShouldAppendResetHint(isFirstContact, agentResult, session));

            foreach (var (body, buttons) in agentResult.ButtonMessages)
            {
                await DelayBetweenWhatsAppSendsAsync(GetInterMessageDelayMs(), cancellationToken);
                if (await SafeSendButtonsAsync(customerPhoneNumber, body, buttons))
                {
                    var transcript = WhatsAppQuickActionButtons.FormatTranscriptLabel(body, buttons);
                    await _sessionService.AddMessageAsync(
                        conversation, "system", transcript, isFromCustomer: false, cancellationToken: cancellationToken);
                }
            }
        }

        return result;
    }

    private static bool ShouldAppendResetHint(
        bool isFirstContact,
        WhatsAppAgentResult agentResult,
        ConversationSessionState session)
    {
        if (isFirstContact || agentResult.ToolsInvoked.Count == 0)
        {
            return false;
        }

        if (agentResult.ButtonMessages.Count > 0)
        {
            return false;
        }

        var conversationalOnly = agentResult.ToolsInvoked.All(t =>
            t is "send_conversational_reply" or "redirect_off_topic" or "ask_gift_clarification");

        return !conversationalOnly
            && agentResult.ToolsInvoked.Any(t =>
                t.StartsWith("search_", StringComparison.Ordinal)
                || t.StartsWith("filter_", StringComparison.Ordinal)
                || t.StartsWith("browse_", StringComparison.Ordinal)
                || t is "list_all_products" or "view_cart" or "start_checkout"
                || t is "add_to_cart" or "add_to_cart_from_message" or "confirm_order" or "select_payment_method");
    }

    private async Task SendAllResponsesAsync(
        string customerPhoneNumber,
        Conversation conversation,
        List<string> responses,
        List<(string Url, string Caption)> imageResponses,
        List<(string Url, string Caption)> videoResponses,
        ConversationSessionState session,
        CancellationToken cancellationToken,
        bool appendResetHint = true)
    {
        var interMessageDelayMs = GetInterMessageDelayMs();
        var deliveredToWhatsApp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var loggedCaptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var text in responses)
        {
            if (await SafeSendTextAsync(customerPhoneNumber, text))
            {
                await _sessionService.AddMessageAsync(
                    conversation, "system", text, isFromCustomer: false, cancellationToken: cancellationToken);
                deliveredToWhatsApp.Add(text.Trim());
            }
            else
            {
                _logger.LogWarning(
                    "WhatsApp text failed for {Phone}; not saving to conversation transcript ({Length} chars)",
                    customerPhoneNumber,
                    text.Length);
            }

            await DelayBetweenWhatsAppSendsAsync(interMessageDelayMs, cancellationToken);
        }

        foreach (var (url, caption) in imageResponses)
        {
            var trimmedCaption = caption.Trim();
            var textAlreadyDelivered = deliveredToWhatsApp.Contains(trimmedCaption);
            var mediaCaption = textAlreadyDelivered ? string.Empty : caption;

            var sent = await SafeSendImageAsync(customerPhoneNumber, url, mediaCaption);
            if (sent)
            {
                if (loggedCaptions.Add(trimmedCaption))
                {
                    await _sessionService.AddMessageAsync(
                        conversation, "system", caption, isFromCustomer: false, cancellationToken: cancellationToken);
                }

                deliveredToWhatsApp.Add(trimmedCaption);
            }
            else if (!textAlreadyDelivered && !deliveredToWhatsApp.Contains(trimmedCaption))
            {
                var fallback = string.IsNullOrWhiteSpace(url)
                    ? caption
                    : $"{caption}\n\nView image: {url}";
                if (await SafeSendTextAsync(customerPhoneNumber, fallback))
                {
                    await _sessionService.AddMessageAsync(
                        conversation, "system", caption, isFromCustomer: false, cancellationToken: cancellationToken);
                    deliveredToWhatsApp.Add(trimmedCaption);
                }
            }

            await DelayBetweenWhatsAppSendsAsync(interMessageDelayMs, cancellationToken);
        }

        foreach (var (url, caption) in videoResponses)
        {
            var trimmedCaption = caption.Trim();
            var textAlreadyDelivered = deliveredToWhatsApp.Contains(trimmedCaption);
            var mediaCaption = textAlreadyDelivered ? string.Empty : caption;

            var sent = await SafeSendVideoAsync(customerPhoneNumber, url, mediaCaption);
            if (sent)
            {
                if (loggedCaptions.Add(trimmedCaption))
                {
                    await _sessionService.AddMessageAsync(
                        conversation, "system", caption, isFromCustomer: false, cancellationToken: cancellationToken);
                }

                deliveredToWhatsApp.Add(trimmedCaption);
            }
            else if (!textAlreadyDelivered && !deliveredToWhatsApp.Contains(trimmedCaption))
            {
                var fallback = string.IsNullOrWhiteSpace(url)
                    ? caption
                    : $"{caption}\n\nView video: {url}";
                if (await SafeSendTextAsync(customerPhoneNumber, fallback))
                {
                    await _sessionService.AddMessageAsync(
                        conversation, "system", caption, isFromCustomer: false, cancellationToken: cancellationToken);
                    deliveredToWhatsApp.Add(trimmedCaption);
                }
            }

            await DelayBetweenWhatsAppSendsAsync(interMessageDelayMs, cancellationToken);
        }

        if (appendResetHint && _conversationOptions.AppendResetHintToReplies)
        {
            var (body, buttons) = WhatsAppQuickActionButtons.ForSession(session, _deliveryService);
            await SendQuickActionButtonsAsync(
                customerPhoneNumber,
                conversation,
                body,
                buttons,
                cancellationToken);
        }
    }

    private async Task SendQuickActionButtonsAsync(
        string customerPhoneNumber,
        Conversation conversation,
        string body,
        IReadOnlyList<(string Id, string Title)> buttons,
        CancellationToken cancellationToken)
    {
        await DelayBetweenWhatsAppSendsAsync(GetInterMessageDelayMs(), cancellationToken);

        if (await SafeSendButtonsAsync(customerPhoneNumber, body, buttons))
        {
            var transcript = WhatsAppQuickActionButtons.FormatTranscriptLabel(body, buttons);
            await _sessionService.AddMessageAsync(
                conversation, "system", transcript, isFromCustomer: false, cancellationToken: cancellationToken);
        }
        else
        {
            _logger.LogWarning(
                "WhatsApp quick-action buttons failed for {Phone}; falling back to text hint",
                customerPhoneNumber);
            if (await SafeSendTextAsync(customerPhoneNumber, SessionResetPrompts.ReplyHint))
            {
                await _sessionService.AddMessageAsync(
                    conversation, "system", SessionResetPrompts.ReplyHint, isFromCustomer: false, cancellationToken: cancellationToken);
            }
        }
    }

    private async Task TryAppendShopContactAsync(
        List<string> responses,
        IReadOnlyList<string> toolsInvoked,
        CancellationToken cancellationToken)
    {
        if (!toolsInvoked.Contains("get_shop_overview"))
        {
            return;
        }

        var settings = await _shopSettings.GetAsync(cancellationToken);
        ShopContactHelper.AppendContactFooterIfMissing(responses, settings);
    }

    private async Task LogActivityAsync(
        Conversation conversation,
        string messageText,
        MessageOrchestratorResult result,
        CancellationToken cancellationToken)
    {
        try
        {
            await _agentActivity.LogAsync(new AgentActivityEntry
            {
                ConversationId = conversation.Id,
                CustomerPhoneNumber = conversation.CustomerPhoneNumber,
                IncomingMessage = messageText,
                Intent = result.Intent,
                ToolsInvoked = result.ToolsInvoked,
                ProductsFound = result.ProductsFound,
                CartItemCount = result.CartItemCount,
                OrderId = result.OrderId,
                SearchMethod = result.SearchMethod,
                ResponseMessageCount = result.ResponseMessages.Count
            }, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to log agent activity for conversation {ConversationId}", conversation.Id);
        }
    }

    private async Task<bool> SafeSendTextAsync(string phone, string text)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                var sent = await _whatsAppService.SendMessageAsync(phone, text);
                if (sent)
                {
                    return true;
                }

                _logger.LogWarning(
                    "WhatsApp text not delivered to {Phone} (attempt {Attempt})",
                    phone,
                    attempt);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send WhatsApp text to {Phone} (attempt {Attempt})", phone, attempt);
            }

            if (attempt == 1)
            {
                await Task.Delay(800);
            }
        }

        return false;
    }

    private async Task<bool> SafeSendButtonsAsync(
        string phone,
        string body,
        IReadOnlyList<(string Id, string Title)> buttons)
    {
        try
        {
            return await _whatsAppService.SendInteractiveButtonsAsync(phone, body, buttons);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send WhatsApp buttons to {Phone}", phone);
            return false;
        }
    }

    private async Task<bool> SafeSendImageAsync(string phone, string url, string caption)
    {
        var normalized = WhatsAppMediaUrlHelper.NormalizeImageUrl(url);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            _logger.LogWarning(
                "Skipping WhatsApp image to {Phone}: unsupported or empty media URL ({Url})",
                phone,
                url);
            return false;
        }

        try
        {
            return await _whatsAppService.SendImageAsync(phone, normalized, caption);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send WhatsApp image to {Phone}: {Url}", phone, normalized);
            return false;
        }
    }

    private async Task<bool> SafeSendVideoAsync(string phone, string url, string caption)
    {
        var normalized = WhatsAppMediaUrlHelper.NormalizeVideoUrl(url);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            _logger.LogWarning(
                "Skipping WhatsApp video to {Phone}: unsupported or empty media URL ({Url})",
                phone,
                url);
            return false;
        }

        try
        {
            return await _whatsAppService.SendVideoAsync(phone, normalized, caption);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send WhatsApp video to {Phone}: {Url}", phone, normalized);
            return false;
        }
    }

    private static List<string> ConsolidateOutboundMessages(IEnumerable<string> messages)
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

    private int GetInterMessageDelayMs()
    {
        var raw = _configuration["WhatsApp:InterMessageDelayMs"];
        return int.TryParse(raw, out var ms) && ms >= 0 ? ms : 400;
    }

    private static async Task DelayBetweenWhatsAppSendsAsync(int delayMs, CancellationToken cancellationToken)
    {
        if (delayMs > 0)
        {
            await Task.Delay(delayMs, cancellationToken);
        }
    }
}
