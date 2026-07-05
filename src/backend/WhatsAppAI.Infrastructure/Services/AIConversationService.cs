using System.Text.Json;
using Microsoft.Extensions.Logging;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.AI;

namespace WhatsAppAI.Infrastructure.Services;

public class AIConversationService : IAIConversationService
{
    private readonly IInferenceClient? _inferenceClient;
    private readonly AIOptions _options;
    private readonly ILogger<AIConversationService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public AIConversationService(
        AIOptions options,
        ILogger<AIConversationService> logger,
        IInferenceClient? inferenceClient = null)
    {
        _options = options;
        _logger = logger;
        _inferenceClient = inferenceClient;
    }

    public async Task<ConversationIntent> ExtractIntentAsync(
        string message,
        string? conversationContext = null,
        CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured || _inferenceClient is null)
        {
            _logger.LogDebug("AI not configured for intent — deferring to agent tools.");
            return CreatePassthroughIntent(message);
        }

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                var intent = await ExtractIntentViaModelAsync(message, conversationContext, cancellationToken);
                if (!string.IsNullOrWhiteSpace(intent.Intent))
                {
                    intent.Intent = intent.Intent.ToLowerInvariant();
                    return intent;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "AI intent extraction attempt {Attempt} failed.", attempt);
            }
        }

        _logger.LogWarning("AI intent extraction exhausted retries — deferring to agent tools.");
        return CreatePassthroughIntent(message);
    }

    private async Task<ConversationIntent> ExtractIntentViaModelAsync(
        string message,
        string? conversationContext,
        CancellationToken cancellationToken)
    {
        const string systemPrompt = """
            You classify WhatsApp gift-shop customer messages. Return ONLY valid JSON, no markdown.
            Schema:
            {
              "intent": "greeting|search|add_to_cart|view_cart|clear_cart|confirm_order|provide_delivery_address|select_payment_method|cancel|help|show_media|show_all_results_media|product_question|general_chat|off_topic|list_catalog|reset_conversation|order_status|cancel_order",
              "searchQuery": "string or null",
              "maxPrice": number or null,
              "category": "string or null",
              "productReference": "1|2|3 or null when user picks a numbered item",
              "includeAllMedia": true or false,
              "recommendFreshSession": true or false,
              "paymentMethod": "cod or razorpay when customer chooses payment, else null",
              "replyText": "optional short reply or null"
            }

            Intent guide:
            - greeting: hi, hello, start
            - search: looking for gifts/products (even vague or unusual requests — still search)
            - product_question: questions about items already shown — price, discount, stock, offers on a specific product
            - general_chat: thank you, thanks, goodbyes, polite shop-related chat, or clarifying questions about gifts/cart/orders
            - off_topic: unrelated to gift shopping — weather, jokes, news, homework, coding, politics, personal advice, etc.
            - list_catalog: wants full product list, all products, what you sell, show catalog
            - show_media: wants photo/image/picture of ONE product (usually by number)
            - show_all_results_media: after a numbered shortlist was shown, wants photos/videos for ALL items from THAT list only (e.g. "show all with images", "show pictures for all 5", "see all of them with photos"). NOT the full shop catalog.
            - clear_cart: empty/remove items from cart ONLY (cart still in same conversation context)
            - reset_conversation: start completely fresh — main menu, start over, new chat, reset everything, begin again (clears cart AND conversation context)
            - view_cart: see what's in cart
            - add_to_cart / confirm_order / help / cancel: as named
            - provide_delivery_address: customer shares name, street, city, pincode during checkout — NOT a product search
            - confirm_order: customer wants to checkout or place order (when cart has items)
            - select_payment_method: customer chooses COD or online pay after payment prompt (including pay_cod / pay_online button replies)
            - order_status: track order, where is my order, delivery status, order history
            - cancel_order: cancel a placed order (not the same as clear_cart)

            IMPORTANT: If shop just asked for delivery details and customer sends address + pincode → provide_delivery_address, NOT search.
            IMPORTANT: Messages with a 6-digit pincode during checkout are delivery addresses, never product searches.

            IMPORTANT: reset_conversation vs clear_cart — "start over" / "main menu" / "reset conversation" / "reset" = reset_conversation; "clear cart" only = clear_cart.
            IMPORTANT: "clear the cart please" is clear_cart, NOT search.
            IMPORTANT: clear_cart vs view_cart — REMOVE items = clear_cart; SEE items = view_cart.

            Use full conversation context. Short replies like "yes", "that one", "add this", "add it to cart" refer to the last product(s) shown.
            For "add this to cart" / "add it" with one product recently shown → add_to_cart with productReference "1".
            For off-topic messages use off_topic (NOT general_chat).
            For thank-you, greetings mid-chat, or shop-related help use general_chat.
            Intent labels are hints for the Copilot agent — the agent decides tools from conversation context.
            For product_question set productReference when they mention a number.
            Do not use search when they are clearly asking about items already shown — use product_question.

            IMPORTANT: "show all products with images" after a search shortlist → show_all_results_media, NOT list_catalog.
            IMPORTANT: list_catalog is for the entire shop inventory, not the last 5 search results.

            includeAllMedia: true when customer wants photos/videos for all items from the LAST shortlist (not full catalog).
            recommendFreshSession: true when customer starts a NEW gift search or browsing topic while an old cart may still exist — NOT when continuing checkout, cart review, add-to-cart, or delivery details.

            category field: ONLY set when the customer explicitly asks for a named category/shelf (e.g. "show mugs category").
            Leave category null for natural gift searches ("romantic gift for wife") — matching uses product descriptions and AI summaries, not admin category labels alone.
            """;

        var userMessage = string.IsNullOrWhiteSpace(conversationContext)
            ? message
            : $"Conversation context:\n{conversationContext}\n\nLatest customer message: {message}";

        var content = await _inferenceClient!.ChatCompleteAsync(systemPrompt, userMessage, cancellationToken);
        var json = ExtractJson(content);
        var intent = JsonSerializer.Deserialize<ConversationIntent>(json, JsonOptions);

        return intent ?? CreatePassthroughIntent(message);
    }

    /// <summary>
    /// No keyword NLU — let the SK agent call get_session_context and pick the right tool.
    /// </summary>
    private static ConversationIntent CreatePassthroughIntent(string message) => new()
    {
        Intent = "general_chat",
        SearchQuery = message.Trim()
    };

    private static string ExtractJson(string content)
    {
        var start = content.IndexOf('{');
        var end = content.LastIndexOf('}');
        if (start >= 0 && end > start)
        {
            return content[start..(end + 1)];
        }

        return content;
    }
}
