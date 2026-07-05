using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.AI;

namespace WhatsAppAI.Infrastructure.AI.Rag;

/// <summary>
/// RAG generation: retrieved products + conversation context → natural WhatsApp replies.
/// </summary>
public class ProductRagService : IProductRagService
{
    private const string ShopRules = """
        Shop rules (never break these):
        - Only mention products and prices from the catalog data provided.
        - Do not invent discounts, products, or stock.
        """ + DiscountPolicyHelper.ShopPolicyForAi + """
        - If catalog is empty for the question, suggest searching with different keywords or a higher budget.
        - Never mention birthdays, anniversaries, or other occasions unless the customer explicitly asked for them.
        - When the customer names who the gift is for, use their EXACT relationship word (e.g. if they said "my father", say "your father" — never swap to mother, wife, etc.).
        - Do not invent recipients from product catalog tags or descriptions.
        - For off-topic questions, politely say you only help with gift shopping — you are not an expert on other topics.
        - Stay warm and concise for WhatsApp (max 320 characters unless answering a detailed product question).
        """;

    private readonly IInferenceClient? _inferenceClient;
    private readonly AIOptions _aiOptions;
    private readonly ILogger<ProductRagService> _logger;

    public ProductRagService(
        AIOptions aiOptions,
        ILogger<ProductRagService> logger,
        IInferenceClient? inferenceClient = null)
    {
        _aiOptions = aiOptions;
        _logger = logger;
        _inferenceClient = inferenceClient;
    }

    public async Task<string> GenerateSearchIntroAsync(
        string userQuery,
        IReadOnlyList<Product> products,
        string conversationContext,
        CancellationToken cancellationToken = default)
    {
        if (products.Count == 0)
        {
            return await GenerateNoResultsReplyAsync(userQuery, conversationContext, cancellationToken);
        }

        if (!_aiOptions.IsConfigured || _inferenceClient is null)
        {
            return $"Here are {products.Count} ideas for \"{userQuery}\":";
        }

        var catalog = BuildProductContextForPresentation(products, userQuery);
        const string systemPrompt = """
            You are a friendly WhatsApp gift shop assistant.
            Using ONLY the product catalog below, write a short intro (2-3 sentences) explaining why these picks match the customer's request.
            Name the products you are presenting — stay consistent with the exact product names in the catalog.
            Follow the customer preference block strictly — never mention conflicting recipients or occasions.
            Never mention birthdays, anniversaries, or other occasions unless the customer explicitly asked for them.
            Mention discount only if list price > selling price in the data.
            Mention they can reply with a number to add to cart.
            Plain text, no markdown.
            """ + ShopRules;

        var userMessage = BuildUserMessageWithPreferences(conversationContext, userQuery, catalog);

        var intro = await CompleteOrFallbackAsync(
            systemPrompt,
            userMessage,
            $"Here are {products.Count} ideas for \"{userQuery}\":",
            cancellationToken);

        return CustomerPreferenceHelper.SanitizeGeneratedText(intro, userQuery, conversationContext);
    }

    public async Task<IReadOnlyList<string>> GenerateProductCaptionsAsync(
        string userQuery,
        IReadOnlyList<Product> products,
        string conversationContext,
        CancellationToken cancellationToken = default)
    {
        if (products.Count == 0)
        {
            return [];
        }

        var recipientLabel = CustomerPreferenceHelper.TryExtractRecipientLabel(userQuery);
        if (recipientLabel is not null)
        {
            return products
                .Select((p, i) => ProductResponseFormatter.FormatProductCaptionForRecipient(
                    p, i + 1, recipientLabel, userQuery))
                .ToList();
        }

        if (!_aiOptions.IsConfigured || _inferenceClient is null)
        {
            return products.Select((p, i) => ProductResponseFormatter.FormatProductCaption(p, i + 1)).ToList();
        }

        var batch = await TryGenerateCaptionBatchAsync(userQuery, products, conversationContext, cancellationToken);
        var results = new string?[products.Count];

        for (var i = 0; i < products.Count; i++)
        {
            if (i < batch.Count && !string.IsNullOrWhiteSpace(batch[i]))
            {
                results[i] = NormalizeProductCaption(batch[i], products[i], i + 1, userQuery, conversationContext);
            }
        }

        var missingIndices = Enumerable.Range(0, products.Count)
            .Where(i => results[i] is null)
            .ToList();

        if (missingIndices.Count > 0)
        {
            var singleTasks = missingIndices.Select(async i =>
            {
                var single = await TryGenerateSingleCaptionAsync(
                    userQuery, products[i], i + 1, conversationContext, cancellationToken);
                return (i, single);
            });

            foreach (var (i, single) in await Task.WhenAll(singleTasks))
            {
                results[i] = single is not null
                    ? NormalizeProductCaption(single, products[i], i + 1, userQuery, conversationContext)
                    : ProductResponseFormatter.FormatProductCaption(products[i], i + 1);
            }
        }

        return results.Select(r => r!).ToList();
    }

    private async Task<List<string>> TryGenerateCaptionBatchAsync(
        string userQuery,
        IReadOnlyList<Product> products,
        string conversationContext,
        CancellationToken cancellationToken)
    {
        var catalog = BuildProductContextForPresentation(products, userQuery);
        var systemPrompt = $"""
            You are a friendly WhatsApp gift shop assistant.
            Write a complete WhatsApp product card for EACH catalog item, personalized to the customer's request.
            REWRITE the product pitch fresh — do NOT copy catalog listing text verbatim.
            Ignore any occasion or recipient in old listing text that conflicts with the customer preference block.
            Use ONLY catalog facts (name, price, SKU, tags). Do not invent features or discounts.
            Each card MUST use this format:
            #N. ProductName
            ID: SKU
            ₹price
            2-3 complete sentences — warm, specific, and finished (never cut off mid-sentence)
            Separate cards with a line containing only ---
            Plain text. Max {ProductResponseFormatter.WhatsAppProductBlurbMaxLength} chars for the sentence block.
            """ + ShopRules;

        try
        {
            var reply = await _inferenceClient!.ChatCompleteAsync(
                systemPrompt,
                BuildUserMessageWithPreferences(conversationContext, userQuery, catalog),
                cancellationToken,
                maxTokens: 1200);

            var parsed = ParseProductCaptions(reply);
            if (parsed.Count > 0)
            {
                return parsed;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Batch product caption generation failed.");
        }

        return [];
    }

    private async Task<string?> TryGenerateSingleCaptionAsync(
        string userQuery,
        Product product,
        int index,
        string conversationContext,
        CancellationToken cancellationToken)
    {
        var catalog = BuildProductContextForPresentation([product], userQuery);
        const string systemPrompt = """
            You are a friendly WhatsApp gift shop assistant.
            Write ONE complete WhatsApp product card personalized to the customer preference block.
            REWRITE fresh — do NOT copy old listing text. Ignore conflicting occasions/recipients in source data.
            Format exactly:
            #N. ProductName
            ID: SKU
            ₹price
            2-3 full personalized sentences
            Plain text only.
            """ + ShopRules;

        try
        {
            var reply = await _inferenceClient!.ChatCompleteAsync(
                systemPrompt,
                BuildUserMessageWithPreferences(conversationContext, userQuery, catalog),
                cancellationToken,
                maxTokens: 450);

            var parsed = ParseProductCaptions(reply);
            if (parsed.Count > 0)
            {
                return NormalizeProductCaption(parsed[0], product, index, userQuery, conversationContext);
            }

            var trimmed = reply.Trim().Trim('"');
            if (trimmed.StartsWith('#'))
            {
                return NormalizeProductCaption(trimmed, product, index, userQuery, conversationContext);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Single product caption generation failed for {Product}", product.Name);
        }

        return null;
    }

    private static string NormalizeProductCaption(
        string caption,
        Product product,
        int index,
        string userQuery,
        string conversationContext)
    {
        var trimmed = caption.Trim().Trim('"');
        var lines = trimmed.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0)
        {
            return ProductResponseFormatter.FormatProductCaption(product, index);
        }

        var header = lines[0].StartsWith('#') ? lines[0] : $"#{index}. {product.Name}";
        var bodyLines = lines.Skip(1)
            .Where(l => !l.StartsWith("ID:", StringComparison.OrdinalIgnoreCase)
                && !l.StartsWith("₹")
                && !l.StartsWith("Rs", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var body = bodyLines.Count > 0
            ? string.Join(' ', bodyLines)
            : ProductResponseFormatter.BuildReadableBlurb(product);

        body = ProductResponseFormatter.TruncateAtSentenceBoundary(body, ProductResponseFormatter.WhatsAppProductBlurbMaxLength);
        body = CustomerPreferenceHelper.SanitizeGeneratedText(body, userQuery, conversationContext);
        var skuLine = string.IsNullOrWhiteSpace(product.Sku) ? string.Empty : $"\nID: {product.Sku}";
        var price = product.GetEffectivePrice();
        return $"{header}{skuLine}\n₹{price:0}\n{body}";
    }

    private static string SanitizeCaptionForPreferences(string body, string userQuery, string conversationContext) =>
        CustomerPreferenceHelper.SanitizeGeneratedText(body, userQuery, conversationContext);

    private static string RemovePhrases(string text, params string[] phrases)
    {
        foreach (var phrase in phrases)
        {
            text = Regex.Replace(text, Regex.Escape(phrase), string.Empty, RegexOptions.IgnoreCase);
        }

        return Regex.Replace(text, @"\s{2,}", " ").Trim(' ', ',', '.', '-');
    }

    private static List<string> ParseProductCaptions(string reply)
    {
        var captions = new List<string>();
        var blocks = reply.Split(["---"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (blocks.Length <= 1 && reply.Contains('#'))
        {
            blocks = Regex.Split(reply.Trim(), @"(?<=\n)(?=#\d+\.)")
                .Where(b => !string.IsNullOrWhiteSpace(b))
                .ToArray();
        }

        foreach (var block in blocks)
        {
            var trimmed = block.Trim().Trim('"');
            if (trimmed.StartsWith('#'))
            {
                captions.Add(trimmed);
            }
        }

        return captions;
    }

    public async Task<string> GenerateCartAddReplyAsync(
        string userMessage,
        string productName,
        string cartSummary,
        string conversationContext,
        CancellationToken cancellationToken = default)
    {
        var fallback =
            $"Added {productName} to your cart.\n\n{cartSummary}\n\nWould you like to *checkout* now, or keep browsing for more gifts?";

        if (!_aiOptions.IsConfigured || _inferenceClient is null)
        {
            return fallback;
        }

        const string systemPrompt = """
            You are a friendly WhatsApp gift shop assistant.
            The customer just added an item to their cart. Write a warm confirmation that:
            1. Confirms what was added (quantity 1 unless cart summary says otherwise)
            2. Shows the cart summary exactly as provided
            3. Asks if they want to checkout now or continue shopping
            Mention they can reply *checkout* to place the order or describe what else they need.
            Plain text, no markdown.
            """ + ShopRules;

        var prompt = new StringBuilder();
        prompt.AppendLine(BuildCustomerPreferenceBlock(userMessage, conversationContext));
        prompt.AppendLine($"Customer action: {userMessage}");
        prompt.AppendLine($"Added product: {productName}");
        prompt.AppendLine("Cart summary:");
        prompt.AppendLine(cartSummary);

        return await CompleteOrFallbackAsync(systemPrompt, prompt.ToString(), fallback, cancellationToken);
    }

    public async Task<string> GenerateCartClearReplyAsync(
        string userMessage,
        bool hadItems,
        string conversationContext,
        CancellationToken cancellationToken = default)
    {
        var fallback = hadItems
            ? "Done — your cart is cleared. What would you like to shop for next?"
            : "Your cart was already empty. Tell me who you're shopping for and I'll find something lovely.";

        if (!_aiOptions.IsConfigured || _inferenceClient is null)
        {
            return fallback;
        }

        const string systemPrompt = """
            You are a friendly WhatsApp gift shop assistant.
            The customer asked to clear their cart. Confirm warmly that the cart is now empty.
            If it was already empty, say so kindly. Invite them to describe what gift they need next.
            Do NOT show products or search results. Do NOT mention items previously in cart unless confirming they were removed.
            Plain text, 2-3 sentences, no markdown.
            """ + ShopRules;

        var prompt = new StringBuilder();
        prompt.AppendLine(BuildCustomerPreferenceBlock(userMessage, conversationContext));
        prompt.AppendLine($"Customer message: {userMessage}");
        prompt.AppendLine(hadItems ? "Cart had items — now cleared." : "Cart was already empty.");

        return await CompleteOrFallbackAsync(systemPrompt, prompt.ToString(), fallback, cancellationToken);
    }

    public async Task<string> GenerateCartViewReplyAsync(
        string userMessage,
        string cartSummary,
        string conversationContext,
        CancellationToken cancellationToken = default)
    {
        var fallback = cartSummary.Contains("empty", StringComparison.OrdinalIgnoreCase)
            ? "Your cart is empty. Tell me what gift you're looking for!"
            : $"{cartSummary}\n\nReply *checkout* to place your order, or tell me what else you'd like to add.";

        if (!_aiOptions.IsConfigured || _inferenceClient is null)
        {
            return fallback;
        }

        const string systemPrompt = """
            You are a friendly WhatsApp gift shop assistant.
            Show the customer's cart using the cart summary provided. Add a warm one-line intro.
            If cart is empty, invite them to browse. If cart has items, mention they can reply *checkout* to order or keep shopping.
            Include the cart summary exactly. Plain text, no markdown.
            """ + ShopRules;

        var prompt = new StringBuilder();
        prompt.AppendLine(BuildCustomerPreferenceBlock(userMessage, conversationContext));
        prompt.AppendLine($"Customer message: {userMessage}");
        prompt.AppendLine("Cart summary:");
        prompt.AppendLine(cartSummary);

        return await CompleteOrFallbackAsync(systemPrompt, prompt.ToString(), fallback, cancellationToken);
    }

    public async Task<string> GenerateNoResultsReplyAsync(
        string userQuery,
        string conversationContext,
        CancellationToken cancellationToken = default)
    {
        if (!_aiOptions.IsConfigured || _inferenceClient is null)
        {
            return "Sorry, I couldn't find matching gifts in our catalog. Try different keywords or a higher budget.";
        }

        const string systemPrompt = """
            You are a friendly WhatsApp gift shop assistant.
            The customer's search returned zero products from our catalog.
            Apologize briefly, suggest 2-3 alternative search ideas based on their message and conversation context
            (e.g. broader category, different occasion, higher budget).
            Do not invent products. Invite them to describe who the gift is for.
            Plain text, no markdown, max 320 characters.
            """ + ShopRules;

        var userMessage = BuildUserMessage(conversationContext, userQuery, catalogContext: null);

        return await CompleteOrFallbackAsync(
            systemPrompt,
            userMessage,
            "Sorry, I couldn't find that in our catalog. Try a broader search like \"gifts under 1000\" or tell me who you're shopping for.",
            cancellationToken);
    }

    public async Task<string> GenerateConversationalReplyAsync(
        string userMessage,
        string conversationContext,
        string? catalogContext,
        ConversationReplyScenario scenario,
        CancellationToken cancellationToken = default)
    {
        if (!_aiOptions.IsConfigured || _inferenceClient is null)
        {
            return scenario switch
            {
                ConversationReplyScenario.ProductQuestion when string.IsNullOrWhiteSpace(catalogContext) =>
                    "Search for gifts first, then I can answer questions about those items.",
                ConversationReplyScenario.OffTopic =>
                    "I'm your gift shop assistant — I can only help with finding gifts, cart, checkout, and orders. What would you like to shop for today?",
                ConversationReplyScenario.GeneralChat =>
                    "You're welcome! Happy to help — let us know anytime if you'd like to shop more or check an order.",
                _ => "Tell me what kind of gift you're looking for — occasion, who it's for, and your budget."
            };
        }

        var systemPrompt = scenario switch
        {
            ConversationReplyScenario.ProductQuestion => """
                You are a friendly WhatsApp gift shop assistant.
                Answer the customer's question using ONLY the product catalog below (items they were recently shown).
                Cover price, discount, stock, and description honestly.
                """ + DiscountPolicyHelper.ShopPolicyForAi + """
                If they ask about discount and there is none in the data, say clearly there is no active offer on that item right now.
                If catalog is empty, ask them to search first.
                Plain text, no markdown, max 400 characters.
                """ + ShopRules,

            ConversationReplyScenario.OffTopic => """
                You are a friendly WhatsApp gift shop assistant.
                The customer asked something unrelated to gift shopping (weather, jokes, news, homework, politics, medical/legal advice, etc.).
                Politely say you are not an expert on that topic — you only help with our gift shop: finding gifts, cart, checkout, and orders.
                Redirect warmly in one sentence to gift shopping. Do not attempt to answer the off-topic question.
                Plain text, no markdown, max 280 characters.
                """ + ShopRules,

            ConversationReplyScenario.GeneralChat => """
                You are a friendly WhatsApp gift shop assistant.
                Reply naturally to casual shop-related messages — thanks, goodbyes, brief help, or light conversation after shopping.
                If they thanked you after an order, respond warmly and offer help if they need anything else.
                If they ask generally about discounts/offers (no specific product), explain offers appear only on selected catalog items when marked; most items may have no individual discount; invite them to search or browse.
                If they want to keep shopping, invite them briefly to browse or reply checkout/cart.
                Plain text, no markdown, max 280 characters.
                """ + ShopRules,

            _ => """
                You are a friendly WhatsApp gift shop assistant.
                Use conversation context to reply naturally. Help with gift ideas, cart, and orders.
                If unsure, suggest searching the catalog or asking what we have in stock.
                Plain text, no markdown, max 320 characters.
                """ + ShopRules
        };

        var prompt = BuildUserMessage(conversationContext, userMessage, catalogContext);

        return await CompleteOrFallbackAsync(
            systemPrompt,
            prompt,
            "Tell me what kind of gift you're looking for — occasion, who it's for, and your budget.",
            cancellationToken);
    }

    public async Task<string> GenerateWelcomeReplyAsync(
        string customerMessage,
        CatalogOverview overview,
        CancellationToken cancellationToken = default)
    {
        var catalogContext = BuildOverviewContext(overview);
        var fallback = overview.TotalInStockProducts > 0
            ? $"Hi! Welcome to our gift shop. We have {overview.TotalInStockProducts} gifts from ₹{overview.MinPrice:0} to ₹{overview.MaxPrice:0}. What can I get for you today?"
            : "Hi! Welcome to our gift shop. What can I get for you today?";

        if (!_aiOptions.IsConfigured || _inferenceClient is null)
        {
            return fallback;
        }

        const string systemPrompt = """
            You are the WhatsApp gift shop assistant welcoming a new customer.
            Using ONLY the catalog overview below, write a warm welcome message that:
            1. Greets them (start with "Hi! Welcome to our gift shop" or similar)
            2. Briefly summarizes what we stock — categories, highlights, price range
            3. Ends by asking what you can get for them (occasion, recipient, budget)
            Do not invent products. Do not show numbered product lists. No markdown. 3-5 sentences.
            """ + ShopRules;

        var userMessage = BuildUserMessage(string.Empty, customerMessage, catalogContext);

        return await CompleteOrFallbackAsync(systemPrompt, userMessage, fallback, cancellationToken);
    }

    public async Task<string> GenerateReturningWelcomeReplyAsync(
        string customerMessage,
        string latestOrderSummary,
        CatalogOverview overview,
        string conversationContext,
        CancellationToken cancellationToken = default)
    {
        var fallback =
            $"Welcome back! {latestOrderSummary} " +
            "Would you like an update on that order, or shall I help you find a new gift today?";

        if (!_aiOptions.IsConfigured || _inferenceClient is null)
        {
            return fallback;
        }

        const string systemPrompt = """
            You are the WhatsApp gift shop assistant welcoming a RETURNING customer who has placed orders before.
            Using the latest order summary and catalog overview:
            1. Welcome them back warmly (not "first time" language)
            2. Mention their most recent order briefly (status/id from summary)
            3. Ask if they want an order update OR to shop for something new
            Do not invent order details. Plain text, no markdown, 3-4 sentences max.
            """ + ShopRules;

        var context = $"Latest order: {latestOrderSummary}\nCatalog: {overview.TotalInStockProducts} products in stock.";
        var userMessage = BuildUserMessage(conversationContext, customerMessage, context);

        return await CompleteOrFallbackAsync(systemPrompt, userMessage, fallback, cancellationToken);
    }

    public async Task<string> GenerateProductSelectionPromptAsync(
        string userMessage,
        int productCount,
        bool hasItemsInCart,
        string conversationContext,
        IReadOnlyList<string>? productNames = null,
        CancellationToken cancellationToken = default)
    {
        var fallback = productCount == 1
            ? "Say *add to cart* if you'd like it, or tell me what you need!"
            : hasItemsInCart
                ? "Tell me which one you'd like — say *add to cart*, the product name, or describe it. Say *checkout* when ready."
                : "Say *add to cart*, name the product, or describe which one you like — no need to use numbers.";

        if (!_aiOptions.IsConfigured || _inferenceClient is null)
        {
            return CustomerPreferenceHelper.TryBuildSelectionPrompt(productCount, hasItemsInCart, userMessage)
                ?? fallback;
        }

        const string systemPrompt = """
            You are a friendly WhatsApp gift shop assistant.
            The customer was just shown product(s) with photos.
            Write ONE short closing line inviting them to add to cart using natural language ONLY.
            Stay consistent with the intro — reference the same products by name when helpful.
            They can say "add to cart", "add this", "I'll take it", or name the product — numbers are optional, not required.
            Do NOT ask them to "reply with number 1" when only one product was shown.
            Do NOT mention buttons, taps, menus, or interactive UI — text-only chat.
            Do NOT say anything is in the cart unless cart status below is "yes".
            Plain text, no markdown, max 200 characters.
            """ + ShopRules;

        var contextBuilder = new StringBuilder();
        contextBuilder.AppendLine($"Products shown: {productCount}. Cart has items: {(hasItemsInCart ? "yes" : "no")}.");
        if (productNames is { Count: > 0 })
        {
            contextBuilder.AppendLine($"Product names: {string.Join(", ", productNames)}.");
        }

        var prompt = BuildUserMessage(conversationContext, userMessage, contextBuilder.ToString());

        var reply = await CompleteOrFallbackAsync(systemPrompt, prompt, fallback, cancellationToken);
        return CustomerPreferenceHelper.SanitizeGeneratedText(reply, userMessage, conversationContext);
    }

    public async Task<string> GenerateSessionResetReplyAsync(
        string userMessage,
        bool hadCartItems,
        CancellationToken cancellationToken = default)
    {
        var fallback = hadCartItems
            ? "Fresh start! I've cleared your cart and we're beginning again. What gift can I help you find today?"
            : "Fresh start! Tell me who you're shopping for and I'll help you find the perfect gift.";

        if (!_aiOptions.IsConfigured || _inferenceClient is null)
        {
            return fallback;
        }

        const string systemPrompt = """
            You are a friendly WhatsApp gift shop assistant.
            The customer asked to start over, reset, or go back to the main menu.
            Confirm warmly that everything is cleared (cart and previous browsing) and they are starting fresh.
            Invite them to tell you who the gift is for, the occasion, or their budget.
            Do NOT mention buttons or menus — this is text-only chat.
            Plain text, no markdown, max 280 characters.
            """ + ShopRules;

        var context = hadCartItems
            ? "They had items in cart before reset."
            : "Cart was already empty.";

        var prompt = BuildUserMessage(string.Empty, userMessage, context);

        return await CompleteOrFallbackAsync(systemPrompt, prompt, fallback, cancellationToken);
    }

    private async Task<string> CompleteOrFallbackAsync(
        string systemPrompt,
        string userMessage,
        string fallback,
        CancellationToken cancellationToken)
    {
        try
        {
            var reply = await _inferenceClient!.ChatCompleteAsync(
                systemPrompt,
                userMessage,
                cancellationToken);

            return string.IsNullOrWhiteSpace(reply) ? fallback : reply.Trim().Trim('"');
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "RAG reply generation failed; using fallback.");
            return fallback;
        }
    }

    private static string BuildUserMessageWithPreferences(string conversationContext, string latestMessage, string? catalogContext)
    {
        var sb = new StringBuilder();
        sb.AppendLine(BuildCustomerPreferenceBlock(latestMessage, conversationContext));
        sb.AppendLine();
        return sb + BuildUserMessage(conversationContext, latestMessage, catalogContext);
    }

    private static string BuildCustomerPreferenceBlock(string latestMessage, string conversationContext) =>
        CustomerPreferenceHelper.BuildPreferenceBlock(latestMessage, conversationContext);

    private static string BuildUserMessage(string conversationContext, string latestMessage, string? catalogContext)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(conversationContext))
        {
            sb.AppendLine("Conversation context:");
            sb.AppendLine(conversationContext);
            sb.AppendLine();
        }

        sb.AppendLine($"Customer message: {latestMessage}");

        if (!string.IsNullOrWhiteSpace(catalogContext))
        {
            sb.AppendLine();
            sb.AppendLine("Product catalog (only source of truth):");
            sb.Append(catalogContext);
        }

        return sb.ToString();
    }

    private static string BuildOverviewContext(CatalogOverview overview)
    {
        if (overview.TotalInStockProducts == 0)
        {
            return "Catalog is empty — no in-stock products.";
        }

        var sb = new StringBuilder();
        sb.AppendLine($"Total in-stock products: {overview.TotalInStockProducts}");
        sb.AppendLine($"Price range: ₹{overview.MinPrice:0} – ₹{overview.MaxPrice:0}");
        foreach (var category in overview.Categories)
        {
            sb.AppendLine(
                $"- {category.Name}: {category.ProductCount} items, ₹{category.MinPrice:0}–₹{category.MaxPrice:0}");
            foreach (var sample in category.SampleProducts)
            {
                sb.AppendLine($"  • {sample.Name} ₹{sample.Price:0} — {sample.ShortDescription}");
            }
        }

        return sb.ToString();
    }

    private static string BuildProductContextForPresentation(IReadOnlyList<Product> products, string? userQuery = null)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < products.Count; i++)
        {
            var p = products[i];
            var discount = FormatDiscount(p.ListPrice, p.Price, p.DiscountPercent);
            var tags = p.Tags.Count > 0
                ? string.Join(", ", userQuery is null
                    ? p.Tags
                    : CustomerPreferenceHelper.FilterCatalogTags(p.Tags, userQuery))
                : "none";
            sb.AppendLine(
                $"{i + 1}. {p.Name} | SKU:{p.Sku} | sell ₹{p.GetEffectivePrice()} | list ₹{p.ListPrice} | {discount} | stock {p.StockQuantity} | category {p.Category} | tags: {tags}");
        }

        return sb.ToString();
    }

    private static string BuildProductContext(IReadOnlyList<Product> products)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < products.Count; i++)
        {
            sb.AppendLine(FormatProductLine(products[i], i + 1));
        }

        return sb.ToString();
    }

    private static string FormatProductLine(Product p, int index)
    {
        var discount = FormatDiscount(p.ListPrice, p.Price, p.DiscountPercent);
        var summary = !string.IsNullOrWhiteSpace(p.AiSummary) ? p.AiSummary : Truncate(p.Description, 120);
        return $"{index}. {p.Name} | SKU:{p.Sku} | sell ₹{p.GetEffectivePrice()} | list ₹{p.ListPrice} | {discount} | stock {p.StockQuantity} | {p.Category}\n   {summary}";
    }

    private static string FormatDiscount(decimal listPrice, decimal price, decimal? discountPercent)
    {
        if (discountPercent is > 0)
        {
            return $"{discountPercent:0}% off";
        }

        if (listPrice > price && listPrice > 0)
        {
            var pct = Math.Round((1 - price / listPrice) * 100, 0);
            return pct > 0 ? $"{pct:0}% off (was ₹{listPrice:0})" : "no discount";
        }

        return "no discount";
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "...";
}
