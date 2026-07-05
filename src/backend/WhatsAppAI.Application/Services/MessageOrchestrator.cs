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
    private readonly IAIConversationService _aiConversation;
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
        IAIConversationService aiConversation,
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
        _aiConversation = aiConversation;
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
        var classifiedIntent = await _aiConversation.ExtractIntentAsync(messageText, chatContext, cancellationToken);

        var checkoutInProgress = CheckoutFlowHelper.IsCheckoutInProgress(session, _deliveryService);

        var sessionReset = false;
        if (await _sessionService.TryFreshStartOnGreetingAsync(
                conversation, session, classifiedIntent.Intent, idleBeforeMessage, cancellationToken))
        {
            sessionReset = true;
        }
        else if (!checkoutInProgress
                 && classifiedIntent.RecommendFreshSession
                 && await _sessionService.TryFreshStartForNewShoppingAsync(
                     conversation, session, classifiedIntent.RecommendFreshSession, cancellationToken))
        {
            sessionReset = true;
        }

        if (sessionReset)
        {
            session = await _sessionService.GetSessionStateAsync(conversation, cancellationToken);
            _logger.LogInformation("Fresh shopping session for {Phone}", customerPhoneNumber);
        }

        var customerMessageCount = await _sessionService.GetCustomerMessageCountSinceContextAsync(
            conversation, cancellationToken);
        var isFirstContact = customerMessageCount == 1;

        var chatTurns = await _chatContextService.GetSessionMessagesAsync(conversation.Id, cancellationToken);
        var sessionStateContext = BuildSessionStateContext(session, isFirstContact);

        ApplyCheckoutSessionIntentOverrides(session, classifiedIntent, messageText, _deliveryService);

        if (CheckoutFlowHelper.IsAwaitingPaymentMethod(session, _deliveryService)
            && string.IsNullOrWhiteSpace(classifiedIntent.PaymentMethod))
        {
            classifiedIntent.PaymentMethod = PaymentMethodHelper.NormalizeChoice(messageText);
        }

        _logger.LogInformation(
            "Checkout-adjusted intent '{Intent}' for message: {Preview}",
            classifiedIntent.Intent,
            messageText.Length > 80 ? messageText[..80] + "…" : messageText);

        if (!_agentService.IsEnabled)
        {
            _logger.LogWarning("SK agent disabled (AI not configured) for {Phone}", customerPhoneNumber);
            return await RunLlmUnavailableAsync(
                customerPhoneNumber, conversation, messageText, sendWhatsAppResponses, cancellationToken);
        }

        try
        {
            return await RunAgentAsync(
                customerPhoneNumber, conversation, messageText, session,
                chatTurns, sessionStateContext, chatContext, isFirstContact,
                sendWhatsAppResponses, classifiedIntent, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Order agent threw for {Phone}", customerPhoneNumber);
            return await RunLlmUnavailableAsync(
                customerPhoneNumber, conversation, messageText, sendWhatsAppResponses, cancellationToken);
        }
    }

    private const string LlmUnavailableMessage =
        "We're having trouble connecting to our AI assistant right now. Please try again in a moment.";

    private async Task<MessageOrchestratorResult> RunLlmUnavailableAsync(
        string customerPhoneNumber,
        Conversation conversation,
        string messageText,
        bool sendWhatsAppResponses,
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
        string sessionStateContext,
        string ragConversationContext,
        bool isFirstContact,
        bool sendWhatsAppResponses,
        ConversationIntent classifiedIntent,
        CancellationToken cancellationToken)
    {
        var agentResult = await _agentService.RunAsync(
            customerPhoneNumber, messageText, session,
            chatHistory, sessionStateContext, ragConversationContext,
            conversation.Id, isFirstContact,
            classifiedIntent, cancellationToken);

        if (agentResult.LlmUnavailable)
        {
            _logger.LogWarning("SK agent reported LLM unavailable for {Phone}", customerPhoneNumber);
            return await RunLlmUnavailableAsync(
                customerPhoneNumber, conversation, messageText, sendWhatsAppResponses, cancellationToken);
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
            await TryAppendShopContactAsync(outbound, classifiedIntent.Intent, cancellationToken);
            await SendAllResponsesAsync(
                customerPhoneNumber, conversation,
                outbound,
                agentResult.Images, agentResult.Videos,
                cancellationToken,
                appendResetHint: !isFirstContact);

            foreach (var (body, buttons) in agentResult.ButtonMessages)
            {
                await _whatsAppService.SendInteractiveButtonsAsync(customerPhoneNumber, body, buttons);
            }
        }

        return result;
    }

    private async Task SendAllResponsesAsync(
        string customerPhoneNumber,
        Conversation conversation,
        List<string> responses,
        List<(string Url, string Caption)> imageResponses,
        List<(string Url, string Caption)> videoResponses,
        CancellationToken cancellationToken,
        bool appendResetHint = true)
    {
        var interMessageDelayMs = GetInterMessageDelayMs();
        var deliveredToWhatsApp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var loggedCaptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var text in responses)
        {
            await _sessionService.AddMessageAsync(conversation, "system", text, isFromCustomer: false, cancellationToken: cancellationToken);
            if (await SafeSendTextAsync(customerPhoneNumber, text))
            {
                deliveredToWhatsApp.Add(text.Trim());
            }

            await DelayBetweenWhatsAppSendsAsync(interMessageDelayMs, cancellationToken);
        }

        foreach (var (url, caption) in imageResponses)
        {
            var trimmedCaption = caption.Trim();
            if (loggedCaptions.Add(trimmedCaption))
            {
                await _sessionService.AddMessageAsync(conversation, "system", caption, isFromCustomer: false, cancellationToken: cancellationToken);
            }

            var textAlreadyDelivered = deliveredToWhatsApp.Contains(trimmedCaption);
            var mediaCaption = textAlreadyDelivered ? string.Empty : caption;

            var sent = await SafeSendImageAsync(customerPhoneNumber, url, mediaCaption);
            if (sent)
            {
                deliveredToWhatsApp.Add(trimmedCaption);
            }
            else if (!textAlreadyDelivered && !deliveredToWhatsApp.Contains(trimmedCaption))
            {
                var fallback = string.IsNullOrWhiteSpace(url)
                    ? caption
                    : $"{caption}\n\nView image: {url}";
                if (await SafeSendTextAsync(customerPhoneNumber, fallback))
                {
                    deliveredToWhatsApp.Add(trimmedCaption);
                }
            }

            await DelayBetweenWhatsAppSendsAsync(interMessageDelayMs, cancellationToken);
        }

        foreach (var (url, caption) in videoResponses)
        {
            var trimmedCaption = caption.Trim();
            if (loggedCaptions.Add(trimmedCaption))
            {
                await _sessionService.AddMessageAsync(conversation, "system", caption, isFromCustomer: false, cancellationToken: cancellationToken);
            }

            var textAlreadyDelivered = deliveredToWhatsApp.Contains(trimmedCaption);
            var mediaCaption = textAlreadyDelivered ? string.Empty : caption;

            var sent = await SafeSendVideoAsync(customerPhoneNumber, url, mediaCaption);
            if (sent)
            {
                deliveredToWhatsApp.Add(trimmedCaption);
            }
            else if (!textAlreadyDelivered && !deliveredToWhatsApp.Contains(trimmedCaption))
            {
                var fallback = string.IsNullOrWhiteSpace(url)
                    ? caption
                    : $"{caption}\n\nView video: {url}";
                if (await SafeSendTextAsync(customerPhoneNumber, fallback))
                {
                    deliveredToWhatsApp.Add(trimmedCaption);
                }
            }

            await DelayBetweenWhatsAppSendsAsync(interMessageDelayMs, cancellationToken);
        }

        if (appendResetHint
            && _conversationOptions.AppendResetHintToReplies
            && responses.Count <= 2
            && (responses.Count > 0 || imageResponses.Count > 0 || videoResponses.Count > 0))
        {
            const string hint = SessionResetPrompts.ReplyHint;
            await _sessionService.AddMessageAsync(
                conversation, "system", hint, isFromCustomer: false, cancellationToken: cancellationToken);
            await SafeSendTextAsync(customerPhoneNumber, hint);
        }
    }

    private async Task TryAppendShopContactAsync(
        List<string> responses,
        string intent,
        CancellationToken cancellationToken)
    {
        if (intent is not "greeting" and not "help")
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
        try
        {
            var sent = await _whatsAppService.SendMessageAsync(phone, text);
            if (!sent)
            {
                _logger.LogWarning(
                    "WhatsApp text not delivered to {Phone} (SendMessageAsync returned false — check Meta API config)",
                    phone);
            }

            return sent;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send WhatsApp text to {Phone}", phone);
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

    private static void ApplyCheckoutSessionIntentOverrides(
        ConversationSessionState session,
        ConversationIntent intent,
        string messageText,
        IDeliveryService delivery)
    {
        if (CheckoutFlowHelper.IsAwaitingPaymentMethod(session, delivery))
        {
            intent.Intent = "select_payment_method";
            return;
        }

        if (CheckoutFlowHelper.IsAwaitingContactPhone(session, delivery))
        {
            intent.Intent = "set_contact_phone";
            return;
        }

        if (session.Cart.Count > 0
            && !delivery.IsAddressReadyForOrder(session.Delivery)
            && CheckoutFlowHelper.TryExtractPincode(messageText, out _))
        {
            intent.Intent = "provide_delivery_address";
        }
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

    private string FormatServedPincodes() =>
        string.Join(", ", _deliveryService.GetServedPincodes());

    private string BuildSessionStateContext(ConversationSessionState session, bool isFirstContact)
    {
        var lines = new List<string>
        {
            "AUTHORITATIVE SESSION STATE (trust this — NOT chat history — for cart and checkout):"
        };

        if (isFirstContact)
        {
            lines.Add("SESSION: first customer message in this shopping session.");
        }

        if (CheckoutFlowHelper.IsCheckoutInProgress(session, _deliveryService))
        {
            lines.Add("CHECKOUT IN PROGRESS — cart has items, delivery NOT complete yet.");
            lines.Add("Customer is likely sharing delivery details — use set_delivery_address_from_message, NOT search_products.");
        }
        else if (CheckoutFlowHelper.IsAwaitingContactPhone(session, _deliveryService))
        {
            lines.Add("CHECKOUT: address saved — waiting for contact phone (set_contact_phone or SAME).");
        }
        else if (session.AwaitingPaymentMethod)
        {
            lines.Add("CHECKOUT: delivery complete — waiting for payment method. Call select_payment_method with cod or razorpay when customer chooses.");
        }

        if (session.Cart.Count > 0)
        {
            var total = session.Cart.Sum(i => i.UnitPrice * i.Quantity);
            lines.Add($"CART: {session.Cart.Count} item(s), ₹{total:0} total.");
            foreach (var item in session.Cart)
            {
                lines.Add($"  • {item.Name} x{item.Quantity}");
            }
        }
        else
        {
            lines.Add("CART: EMPTY — customer has NOT added anything yet. Do NOT say items are in their cart.");
        }

        if (session.Delivery.HasAnyField)
        {
            lines.Add(_deliveryService.IsAddressReadyForOrder(session.Delivery)
                ? $"DELIVERY SAVED: {ProductResponseFormatter.FormatDeliverySummary(session.Delivery)}"
                : $"DELIVERY PARTIAL (incomplete or unserved pincode): {ProductResponseFormatter.FormatDeliverySummary(session.Delivery)}");
        }
        else if (session.Cart.Count > 0)
        {
            lines.Add($"DELIVERY: not collected — served pincodes in {_deliveryService.ServiceAreaLabel}: {FormatServedPincodes()}");
        }

        if (session.LastSearchResults.Count > 0)
        {
            if (!string.IsNullOrWhiteSpace(session.LastSearchQuery))
            {
                lines.Add(
                    $"LAST SHOWN LIST: \"{session.LastSearchQuery}\" ({(session.LastResultsFromCatalogList ? "full catalog" : "search shortlist")}, {session.LastSearchResults.Count} items)");
            }

            lines.Add("Last shown products:");
            foreach (var item in session.LastSearchResults)
            {
                lines.Add($"  {item.Index}. {item.Name} — ₹{item.Price}");
            }
        }

        return string.Join("\n", lines);
    }
}
