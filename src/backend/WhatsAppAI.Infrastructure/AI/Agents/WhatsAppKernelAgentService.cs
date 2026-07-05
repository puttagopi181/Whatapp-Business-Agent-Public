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

public class WhatsAppKernelAgentService : IWhatsAppAgentService
{
    private const string SystemPrompt = """
        You are the friendly WhatsApp sales agent for our gift shop. You help customers discover gifts and complete orders end-to-end.
        You are NOT a chatbot with command menus. Speak naturally like a helpful shop assistant.

        WORKFLOW (use tools — never guess catalog data):
        0. When unsure what the customer means, call get_session_context FIRST — it shows cart, last products shown, and delivery status
        1. First message — call get_shop_overview, welcome the customer, summarize what we stock from tool data, ask what they're looking for
        2. Full catalog — call list_all_products when they ask for all products, full list, or what you have in stock
        3. Discovery — search_products, filter_by_budget, or filter_by_occasion when they describe needs (matches product description + AI summary, not category alone)
        4. Similar/compare — get_similar_products, compare_products using item numbers from last results
        5. Product questions — get_product_details or show_product_photo for price, discount, stock, or images of ONE item
        5b. After a search shortlist, if they ask to see ALL those items with photos/videos — call show_all_last_results_media (last list only, NOT full catalog)
        6. Selection — add_to_cart with itemNumber from the shortlist (use productReference from pre-classification). When only one product was shown, use itemNumber 1.
        7. clear_cart when they ask to clear or remove cart items only — NOT a full reset
        8. reset_conversation when they want to start over, main menu, reset everything, begin again — clears cart AND context
        9. view_cart when they ask what's in their cart — NEVER search products for this
        10. After add_to_cart / view_cart / clear_cart / reset_conversation the shop sends the reply automatically — do NOT repeat

        11. Checkout flow — when cart has items:
            a. Customer says checkout → confirm_order (or ask for address + contact phone if missing)
            b. Customer sends name + address + pincode + phone → set_delivery_address_from_message then confirm_order
            c. If address saved but phone missing → set_contact_phone (pass SAME for this WhatsApp number)
            d. After address + phone are complete → confirm_order prompts payment; then select_payment_method with cod or razorpay
            e. NEVER search_products during checkout or when customer shares delivery details
        12. Delivery — set_delivery_address_from_message (natural language) or set_delivery_address (structured fields)
        13. Checkout — confirm_order when customer wants to place order; select_payment_method ONLY when awaiting payment and customer picks COD or online pay
        14. Order tracking — get_order_history when they ask about order status, delivery, or past orders
        15. Cancel placed order — cancel_order with order ID prefix (not clear_cart)

        RULES:
        - reset_conversation vs clear_cart: "start over" / "main menu" = reset_conversation; "clear my cart" only = clear_cart
        - If AI PRE-CLASSIFIED INTENT is provided, follow its recommended tool — do not contradict it with search_products
        - clear_cart / view_cart are cart operations — never call search_products or list_all_products for them
        - Always use tools for catalog, cart, orders, and delivery — never invent products or prices
        - Do NOT ask for delivery address until they want to checkout
        - After list_all_products or search_products, product cards and photos are sent automatically — reply with ONE short line only (or stay completely silent)
        - After show_all_last_results_media, photos for the last shortlist only are sent — stay silent or one short line; never call list_all_products for this
        - NEVER repeat product names, prices, or numbered lists in your reply when search/list tools already ran
        - After add_to_cart, view_cart, clear_cart, or reset_conversation, do NOT list the cart again — the tool already sent it
        - TEXT-ONLY chat: never use buttons, lists, or menus — customers reply with numbers or natural language
        - Customers can say "start over" or "main menu" anytime to reset via reset_conversation
        - Read the FULL chat history in this ChatHistory — every prior customer and shop message in order
        - Short replies like "add this", "yes", "2", "that one" refer to products and context from chat history
        - Never ask customers to reply with a number when only one product was shown — say "add to cart" instead
        """;

    private const string FirstContactPrompt = """
        FIRST CONTACT: This is the customer's first message in this conversation.
        1. Call get_shop_overview to scan our full in-stock catalog
        2. Write a warm welcome starting with "Hi! Welcome to our gift shop" (or similar)
        3. Briefly summarize what we have using ONLY the tool data — categories, highlights, price range
        4. End by asking what you can get for them (occasion, who it's for, budget)
        5. Do NOT call search_products or list_all_products — no product photos on the first message
        Keep it natural, 3-5 sentences, conversational.
        """;

    private readonly AIOptions _options;
    private readonly GiftShopAgentContext _context;
    private readonly GiftShopKernelPlugin _plugin;
    private readonly IProductRagService _rag;
    private readonly ILogger<WhatsAppKernelAgentService> _logger;

    public WhatsAppKernelAgentService(
        AIOptions options,
        GiftShopAgentContext context,
        GiftShopKernelPlugin plugin,
        IProductRagService rag,
        ILogger<WhatsAppKernelAgentService> logger)
    {
        _options = options;
        _context = context;
        _plugin = plugin;
        _rag = rag;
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
        _context.Bind(customerPhone, session, userMessage, ragConversationContext, conversationId, classifiedIntent);
        var kernel = BuildKernel();
        var chat = kernel.GetRequiredService<IChatCompletionService>();
        var history = BuildChatHistory(chatHistory, sessionStateContext, userMessage, classifiedIntent, isFirstContact);

        // Run the classified tool first (Copilot-style) so catalog/RAG output survives LLM timeouts on Render.
        await BootstrapRequiredToolAsync(classifiedIntent, isFirstContact, cancellationToken);

        var settings = CreateExecutionSettings(isFirstContact);
        ChatMessageContent? response = null;

        // Welcome is fully produced by get_shop_overview + RAG — skip the heavy agent loop when bootstrap succeeded.
        if (classifiedIntent?.Intent is "greeting" or "help"
            && HasCustomerFacingOutput(null))
        {
            _logger.LogInformation("Welcome delivered via tool bootstrap for {Phone}", customerPhone);
            return BuildAgentResult(classifiedIntent, isFirstContact, response);
        }

        if (classifiedIntent?.Intent == "show_all_results_media"
            && HasCustomerFacingOutput(null))
        {
            _logger.LogInformation("Last-results media delivered via tool bootstrap for {Phone}", customerPhone);
            return BuildAgentResult(classifiedIntent, isFirstContact, response);
        }

        if (ShouldSkipAgentLoopAfterBootstrap(classifiedIntent) && HasCustomerFacingOutput(null))
        {
            _logger.LogInformation(
                "Checkout/cart action delivered via tool bootstrap for {Phone}; tools=[{Tools}]",
                customerPhone,
                string.Join(", ", _context.ToolsInvoked));
            return BuildAgentResult(classifiedIntent, isFirstContact, response);
        }

        if (IsConversationalOnlyIntent(classifiedIntent))
        {
            _logger.LogInformation("Using lightweight conversational reply for {Phone}", customerPhone);
            return await BuildConversationalResultAsync(classifiedIntent, isFirstContact, cancellationToken);
        }

        response = await InvokeAgentAsync(chat, history, settings, kernel, cancellationToken);

        if (!HasCustomerFacingOutput(response)
            && IntentRequiresToolInvocation(classifiedIntent, isFirstContact)
            && _context.ToolsInvoked.Count == 0)
        {
            var requiredTool = GetRequiredTool(classifiedIntent, isFirstContact);
            _logger.LogWarning(
                "Order agent did not invoke {Tool} for intent {Intent}; retrying with required tool hint",
                requiredTool,
                classifiedIntent?.Intent);

            history.AddSystemMessage(
                $"CRITICAL: Call the {requiredTool} function NOW using the customer's latest message. Do not reply without calling it.");
            settings.Temperature = 0f;
            response = await InvokeAgentAsync(chat, history, settings, kernel, cancellationToken);
        }

        if (!HasCustomerFacingOutput(response) && _context.ToolsInvoked.Count > 0)
        {
            _logger.LogWarning(
                "Order agent invoked tools [{Tools}] but produced no customer output; retrying LLM",
                string.Join(", ", _context.ToolsInvoked));

            settings.Temperature = 0f;
            response = await InvokeAgentAsync(chat, history, settings, kernel, cancellationToken);
        }

        if (!HasCustomerFacingOutput(response))
        {
            if (_context.TextMessages.Count > 0 || _context.Images.Count > 0 || _context.Videos.Count > 0 || _context.OrderId.HasValue)
            {
                _logger.LogWarning(
                    "LLM step failed for {Phone} but tool bootstrap produced output; tools=[{Tools}]",
                    customerPhone,
                    string.Join(", ", _context.ToolsInvoked));
                return BuildAgentResult(classifiedIntent, isFirstContact, response);
            }

            _logger.LogWarning(
                "Order agent produced no output for {Phone}: intent={Intent}, tools=[{Tools}]; trying conversational fallback",
                customerPhone,
                classifiedIntent?.Intent ?? "unknown",
                string.Join(", ", _context.ToolsInvoked));

            return await BuildConversationalResultOrUnavailableAsync(
                classifiedIntent, isFirstContact, cancellationToken);
        }

        return BuildAgentResult(classifiedIntent, isFirstContact, response);
    }

    private static bool IsConversationalOnlyIntent(ConversationIntent? intent) =>
        intent?.Intent is "general_chat" or "off_topic" or "cancel";

    private static ConversationReplyScenario GetConversationalScenario(ConversationIntent? intent) =>
        intent?.Intent == "off_topic"
            ? ConversationReplyScenario.OffTopic
            : ConversationReplyScenario.GeneralChat;

    private async Task<WhatsAppAgentResult> BuildConversationalResultAsync(
        ConversationIntent? classifiedIntent,
        bool isFirstContact,
        CancellationToken cancellationToken)
    {
        var scenario = GetConversationalScenario(classifiedIntent);
        var reply = await _rag.GenerateConversationalReplyAsync(
            _context.UserMessage,
            _context.ConversationContext,
            catalogContext: null,
            scenario,
            cancellationToken);

        return new WhatsAppAgentResult
        {
            Intent = classifiedIntent?.Intent ?? (isFirstContact ? "first_contact" : "general_chat"),
            TextMessages = [reply.Trim()],
            CartItemCount = _context.Session.Cart.Count,
            ToolsInvoked = _context.ToolsInvoked.ToList()
        };
    }

    private async Task<WhatsAppAgentResult> BuildConversationalResultOrUnavailableAsync(
        ConversationIntent? classifiedIntent,
        bool isFirstContact,
        CancellationToken cancellationToken)
    {
        try
        {
            var scenario = GetConversationalScenario(classifiedIntent);
            var reply = await _rag.GenerateConversationalReplyAsync(
                _context.UserMessage,
                _context.ConversationContext,
                catalogContext: null,
                scenario,
                cancellationToken);

            if (!string.IsNullOrWhiteSpace(reply))
            {
                return new WhatsAppAgentResult
                {
                    Intent = classifiedIntent?.Intent ?? (isFirstContact ? "first_contact" : "general_chat"),
                    TextMessages = [reply.Trim()],
                    CartItemCount = _context.Session.Cart.Count,
                    ToolsInvoked = _context.ToolsInvoked.ToList()
                };
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Conversational fallback failed for {Phone}", _context.CustomerPhone);
        }

        return new WhatsAppAgentResult
        {
            LlmUnavailable = true,
            Intent = classifiedIntent?.Intent ?? (isFirstContact ? "first_contact" : "agent"),
            ToolsInvoked = _context.ToolsInvoked.ToList(),
            CartItemCount = _context.Session.Cart.Count
        };
    }

    private WhatsAppAgentResult BuildAgentResult(
        ConversationIntent? classifiedIntent,
        bool isFirstContact,
        ChatMessageContent? response)
    {
        var reply = response?.Content?.Trim();
        var textMessages = ConsolidateMessages(_context.TextMessages);
        if (!string.IsNullOrWhiteSpace(reply) && !ShouldSkipAgentReply(reply, textMessages, _context))
        {
            textMessages.Add(reply);
        }

        return new WhatsAppAgentResult
        {
            Intent = classifiedIntent?.Intent ?? (isFirstContact ? "first_contact" : "agent"),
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

    private async Task BootstrapRequiredToolAsync(
        ConversationIntent? intent,
        bool isFirstContact,
        CancellationToken cancellationToken)
    {
        if (intent is null || !IntentRequiresToolInvocation(intent, isFirstContact))
        {
            return;
        }

        var tool = GetRequiredTool(intent, isFirstContact);
        _logger.LogInformation("Bootstrapping SK tool {Tool} for intent {Intent}", tool, intent.Intent);

        try
        {
            switch (tool)
            {
                case "get_shop_overview":
                    await _plugin.GetShopOverviewAsync();
                    break;
                case "search_products":
                    await _plugin.SearchProductsAsync(
                        !string.IsNullOrWhiteSpace(intent.SearchQuery) ? intent.SearchQuery : _context.UserMessage,
                        intent.MaxPrice,
                        intent.Category);
                    break;
                case "list_all_products":
                    await _plugin.ListAllProductsAsync();
                    break;
                case "get_order_history":
                    await _plugin.GetOrderHistoryAsync();
                    break;
                case "view_cart":
                    await _plugin.ViewCartAsync();
                    break;
                case "show_all_last_results_media":
                    await _plugin.ShowAllLastResultsMediaAsync();
                    break;
                case "add_to_cart":
                    var itemNumber = 0;
                    if (intent.ProductReference is { } productRef
                        && int.TryParse(productRef, out var parsedItem))
                    {
                        itemNumber = parsedItem;
                    }
                    else if (_context.Session.LastSearchResults.Count == 1)
                    {
                        itemNumber = 1;
                    }

                    await _plugin.AddToCart(itemNumber);
                    break;
                case "confirm_order":
                    await _plugin.ConfirmOrderAsync();
                    break;
                case "set_delivery_address_from_message":
                    await _plugin.SetDeliveryAddressFromMessageAsync(_context.UserMessage);
                    break;
                case "set_contact_phone":
                    await _plugin.SetContactPhone(ResolveContactPhoneBootstrapArg(_context.UserMessage));
                    break;
                case "select_payment_method":
                    await _plugin.SelectPaymentMethodAsync(
                        _context.ClassifiedIntent?.PaymentMethod ?? _context.UserMessage,
                        cancellationToken);
                    break;
                case "reset_conversation":
                    await _plugin.ResetConversationAsync(cancellationToken);
                    break;
                case "clear_cart":
                    await _plugin.ClearCartAsync();
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Tool bootstrap failed for {Tool}", tool);
        }
    }

    private ChatHistory BuildChatHistory(
        IReadOnlyList<ChatTurn> chatHistory,
        string sessionStateContext,
        string userMessage,
        ConversationIntent? classifiedIntent,
        bool isFirstContact)
    {
        var history = new ChatHistory();
        history.AddSystemMessage(SystemPrompt);
        if (isFirstContact)
        {
            history.AddSystemMessage(FirstContactPrompt);
        }

        if (!string.IsNullOrWhiteSpace(sessionStateContext))
        {
            history.AddSystemMessage(sessionStateContext);
        }

        ApplyChatHistory(history, chatHistory, userMessage);

        if (chatHistory.Count > 0)
        {
            history.AddSystemMessage(
                $"SESSION CHAT TRANSCRIPT: {chatHistory.Count} prior message(s) are loaded above in ChatHistory. " +
                "Use them to resolve ambiguous references, checkout state, and product picks.");
        }

        if (classifiedIntent is not null)
        {
            history.AddSystemMessage(BuildIntentHint(classifiedIntent, isFirstContact));
        }

        return history;
    }

    private static OpenAIPromptExecutionSettings CreateExecutionSettings(bool isFirstContact) => new()
    {
        Temperature = isFirstContact ? 0.45f : 0.25f,
        ToolCallBehavior = ToolCallBehavior.AutoInvokeKernelFunctions,
        MaxTokens = isFirstContact ? 600 : 500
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
                _logger.LogWarning(ex, "Order agent LLM attempt 1 failed; retrying with temperature 0");
                settings.Temperature = 0f;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Order agent LLM attempt {Attempt} failed", attempt);
            }
        }

        return response;
    }

    private bool HasCustomerFacingOutput(ChatMessageContent? response) =>
        _context.TextMessages.Count > 0
        || _context.Images.Count > 0
        || _context.Videos.Count > 0
        || _context.ButtonMessages.Count > 0
        || _context.OrderId.HasValue
        || !string.IsNullOrWhiteSpace(response?.Content);

    private static bool IntentRequiresToolInvocation(ConversationIntent? intent, bool isFirstContact)
    {
        if (intent is null)
        {
            return false;
        }

        return intent.Intent switch
        {
            "search" or "list_catalog" or "add_to_cart" or "view_cart" or "clear_cart"
                or "show_media" or "show_all_results_media" or "product_question" or "reset_conversation"
                or             "confirm_order" or "provide_delivery_address" or "select_payment_method" or "set_contact_phone"
                or "order_status" or "cancel_order" => true,
            "greeting" or "help" => true,
            _ => false
        };
    }

    private static string GetRequiredTool(ConversationIntent? intent, bool isFirstContact)
    {
        if (intent is null)
        {
            return "get_session_context";
        }

        return intent.Intent switch
        {
            "clear_cart" => "clear_cart",
            "reset_conversation" => "reset_conversation",
            "view_cart" => "view_cart",
            "add_to_cart" => "add_to_cart",
            "confirm_order" => "confirm_order",
            "select_payment_method" => "select_payment_method",
            "provide_delivery_address" => "set_delivery_address_from_message",
            "set_contact_phone" => "set_contact_phone",
            "show_media" => "show_product_photo",
            "show_all_results_media" => "show_all_last_results_media",
            "product_question" => "get_product_details",
            "search" => "search_products",
            "list_catalog" => "list_all_products",
            "order_status" => "get_order_history",
            "cancel_order" => "cancel_order",
            "greeting" or "help" => "get_shop_overview",
            _ => "get_session_context"
        };
    }

    private static bool ShouldSkipAgentLoopAfterBootstrap(ConversationIntent? intent)
    {
        if (intent is null)
        {
            return false;
        }

        return intent.Intent switch
        {
            "provide_delivery_address" or "set_contact_phone" or "confirm_order" or "select_payment_method"
                or "add_to_cart" or "view_cart" or "clear_cart" or "reset_conversation" or "show_media"
                or "order_status" => true,
            _ => false
        };
    }

    private static string ResolveContactPhoneBootstrapArg(string userMessage) =>
        DeliveryPhoneHelper.TryParse(userMessage, out _)
            ? userMessage
            : DeliveryPhoneHelper.IsSameAsWhatsAppRequest(userMessage)
                ? "SAME"
                : userMessage;

    private static bool ShouldSkipAgentReply(string reply, List<string> structuredTexts, GiftShopAgentContext context)
    {
        if (structuredTexts.Count == 0)
        {
            return false;
        }

        var normalizedReply = reply.Trim().ToLowerInvariant();
        if (normalizedReply.Contains("here are") && normalizedReply.Contains("gift"))
        {
            return true;
        }

        if (structuredTexts.Any(t => t.Contains("gift ideas", StringComparison.OrdinalIgnoreCase)
            || t.Contains("full catalog", StringComparison.OrdinalIgnoreCase)
            || t.Contains("everything we have", StringComparison.OrdinalIgnoreCase))
            && normalizedReply.Length < 120)
        {
            return structuredTexts.Any(t =>
                t.Contains('#') || t.Contains("₹") || t.Contains("gift ideas", StringComparison.OrdinalIgnoreCase)
                || t.Contains("full catalog", StringComparison.OrdinalIgnoreCase));
        }

        if (context.ToolsInvoked.Contains("add_to_cart")
            || context.ToolsInvoked.Contains("clear_cart")
            || context.ToolsInvoked.Contains("view_cart")
            || context.ToolsInvoked.Contains("reset_conversation")
            || context.ToolsInvoked.Contains("set_delivery_address_from_message")
            || context.ToolsInvoked.Contains("set_delivery_address")
            || context.ToolsInvoked.Contains("confirm_order")
            || context.ToolsInvoked.Contains("select_payment_method"))
        {
            return true;
        }

        if (context.ToolsInvoked.Contains("search_products")
            || context.ToolsInvoked.Contains("filter_by_budget")
            || context.ToolsInvoked.Contains("filter_by_occasion")
            || context.ToolsInvoked.Contains("list_all_products")
            || context.ToolsInvoked.Contains("show_all_last_results_media"))
        {
            if (structuredTexts.Count > 0)
            {
                return true;
            }

            return structuredTexts.Any(t => t.Contains('#') || t.Contains('₹'))
                && normalizedReply.Length < 200;
        }

        return false;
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

    private static string BuildIntentHint(ConversationIntent intent, bool isFirstContact)
    {
        var tool = GetRequiredTool(intent, isFirstContact);

        var hint = $"""
            AI PRE-CLASSIFIED INTENT: {intent.Intent}
            Recommended primary tool: {tool}
            """;

        if (!string.IsNullOrWhiteSpace(intent.SearchQuery))
        {
            hint += $"\nSearch focus: {intent.SearchQuery}";
        }

        if (!string.IsNullOrWhiteSpace(intent.ProductReference))
        {
            hint += $"\nProduct/item number referenced: {intent.ProductReference}";
        }

        if (intent.MaxPrice is > 0)
        {
            hint += $"\nBudget hint (INR): {intent.MaxPrice:0}";
        }

        if (!string.IsNullOrWhiteSpace(intent.PaymentMethod))
        {
            hint += $"\nPayment choice: {intent.PaymentMethod}";
        }

        if (intent.IncludeAllMedia)
        {
            hint += "\nCustomer wants photos/videos for all items from the last shortlist — use show_all_last_results_media or set includeAllMedia on search.";
        }

        if (intent.RecommendFreshSession)
        {
            hint += "\nCustomer is starting a new shopping topic — stale cart may need reset_conversation if appropriate.";
        }

        hint += $"\nYou MUST call {tool} this turn before replying to the customer.";
        hint += "\nDo NOT call search_products for clear_cart or view_cart.";
        return hint;
    }

    private Kernel BuildKernel()
    {
        var builder = Kernel.CreateBuilder();

        if (_options.IsGitHubModels)
        {
            builder.AddOpenAIChatCompletion(
                modelId: _options.Model,
                apiKey: _options.ApiKey,
                endpoint: new Uri($"{_options.GitHubModels.BaseUrl.TrimEnd('/')}/v1/"));
        }
        else
        {
            var model = _options.Model.Contains('/')
                ? _options.Model.Split('/')[1]
                : _options.Model;
            builder.AddOpenAIChatCompletion(model, _options.ApiKey);
        }

        var kernel = builder.Build();
        kernel.Plugins.AddFromObject(_plugin, "GiftShop");
        return kernel;
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "...";
}
