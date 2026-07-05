using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Infrastructure.AI.Agents;

/// <summary>
/// Semantic Kernel plugin — each function reads/writes real catalog and session state.
/// </summary>
[Description("WhatsApp gift shop tools — all shopping actions. Semantic Kernel sends these function schemas to the model automatically; read each Description to choose the right one.")]
public class GiftShopKernelPlugin
{
    private readonly GiftShopAgentContext _ctx;
    private readonly IProductSearchService _search;
    private readonly ICategoryService _categories;
    private readonly IOrderService _orders;
    private readonly IDeliveryService _delivery;
    private readonly IProductRagService _rag;
    private readonly IConversationSessionService _sessions;
    private readonly IDeliveryAddressParser _addressParser;
    private readonly IPaymentService _payment;
    private readonly ILogger<GiftShopKernelPlugin> _logger;

    public GiftShopKernelPlugin(
        GiftShopAgentContext ctx,
        IProductSearchService search,
        ICategoryService categories,
        IOrderService orders,
        IDeliveryService delivery,
        IProductRagService rag,
        IConversationSessionService sessions,
        IDeliveryAddressParser addressParser,
        IPaymentService payment,
        ILogger<GiftShopKernelPlugin> logger)
    {
        _ctx = ctx;
        _search = search;
        _categories = categories;
        _orders = orders;
        _delivery = delivery;
        _rag = rag;
        _sessions = sessions;
        _addressParser = addressParser;
        _payment = payment;
        _logger = logger;
    }

    [KernelFunction("get_session_context")]
    [Description("SESSION SNAPSHOT — call first when ambiguous. Returns cart lines, delivery progress, checkoutPhase (browsing | awaiting_delivery_address | awaiting_contact_phone | awaiting_payment_method | ready_to_confirm_order), lastShownProducts with item numbers, isFirstContact, and suggestedTools. Never guess cart or checkout state from chat history alone.")]
    public string GetSessionContext()
    {
        _ctx.RecordTool("get_session_context");
        var delivery = _ctx.Session.Delivery;
        var cartTotal = _ctx.Session.Cart.Sum(i => i.UnitPrice * i.Quantity);
        var checkoutPhase = ResolveCheckoutPhase();
        var suggestedTools = SuggestToolsForPhase(checkoutPhase);

        return JsonSerializer.Serialize(new
        {
            isFirstContact = _ctx.IsFirstContact,
            checkoutPhase,
            suggestedTools,
            cartItemCount = _ctx.Session.Cart.Count,
            cartTotalInr = cartTotal,
            cartItems = _ctx.Session.Cart.Select((item, i) => new
            {
                line = i + 1,
                item.Name,
                item.Quantity,
                lineTotal = item.UnitPrice * item.Quantity
            }),
            deliveryAddressComplete = _delivery.IsAddressReadyForOrder(delivery),
            deliverySummary = delivery.HasAnyField
                ? ProductResponseFormatter.FormatDeliverySummary(delivery)
                : null,
            contactPhone = string.IsNullOrWhiteSpace(delivery.ContactPhone) ? null : delivery.ContactPhone,
            contactPhoneComplete = !string.IsNullOrWhiteSpace(delivery.ContactPhone),
            deliveryArea = _delivery.ServiceAreaLabel,
            servedPincodes = _delivery.GetServedPincodes(),
            lastShownProducts = _ctx.Session.LastSearchResults.Select(r => new
            {
                r.Index,
                r.Name,
                priceInr = r.Price,
                r.StockQuantity
            }),
            canCheckout = _ctx.Session.Cart.Count > 0 && _delivery.IsAddressReadyForOrder(delivery),
            awaitingPaymentMethod = _ctx.Session.AwaitingPaymentMethod,
            customerMessage = _ctx.UserMessage
        });
    }

    private string ResolveCheckoutPhase()
    {
        if (_ctx.Session.AwaitingPaymentMethod)
        {
            return "awaiting_payment_method";
        }

        if (_ctx.Session.Cart.Count == 0)
        {
            return _ctx.IsFirstContact ? "first_contact_browsing" : "browsing";
        }

        if (!_delivery.IsAddressReadyForOrder(_ctx.Session.Delivery))
        {
            return CheckoutFlowHelper.IsAwaitingContactPhone(_ctx.Session, _delivery)
                ? "awaiting_contact_phone"
                : "awaiting_delivery_address";
        }

        return "ready_to_confirm_order";
    }

    private static IReadOnlyList<string> SuggestToolsForPhase(string checkoutPhase) =>
        checkoutPhase switch
        {
            "first_contact_browsing" => ["get_shop_overview", "search_products", "search_gifts_for_recipient", "get_shopping_help"],
            "browsing" => ["search_products", "filter_by_occasion", "search_gifts_for_recipient", "list_all_products", "view_cart", "refine_last_search"],
            "awaiting_delivery_address" => ["set_delivery_address_from_message", "check_pincode", "get_checkout_status", "view_cart"],
            "awaiting_contact_phone" => ["set_contact_phone", "get_delivery_address", "get_checkout_status"],
            "awaiting_payment_method" => ["select_payment_method", "get_checkout_status", "view_cart"],
            "ready_to_confirm_order" => ["start_checkout", "confirm_order", "view_cart"],
            _ => ["get_session_context", "search_products", "get_shopping_help"]
        };

    [KernelFunction("get_shop_overview")]
    [Description("WELCOME & CATALOG SUMMARY — use on first customer message (hi, hello, hey) or when they ask what you sell / about the shop. Sends a warm welcome with categories, price range, and sample products. Returning customers get their latest order mentioned. Do NOT use when they already asked for a specific gift search — use search_products instead. Do NOT use mid-flow when cart, last search results, or checkout is active — use get_session_context instead.")]
    public async Task<string> GetShopOverviewAsync()
    {
        _ctx.RecordTool("get_shop_overview");

        if (ConversationFlowHelper.IsMidFlow(_ctx.Session, _delivery))
        {
            return JsonSerializer.Serialize(new
            {
                blocked = true,
                reason = "mid_flow_active",
                checkoutPhase = ResolveCheckoutPhase(),
                message = "Customer is mid shopping or checkout. Continue the active flow — do not send welcome overview."
            });
        }

        var overview = await _search.GetCatalogOverviewAsync();
        var recentOrders = await _orders.GetRecentByPhoneAsync(_ctx.CustomerPhone, 1);

        string welcome;
        if (recentOrders.Count > 0)
        {
            var latest = recentOrders[0];
            var shortId = latest.Id.ToString()[..8].ToUpper();
            var orderSummary =
                $"Order #{shortId} — {latest.Status} — ₹{latest.TotalAmount:0} ({latest.CreatedAt:dd MMM yyyy})";
            welcome = await _rag.GenerateReturningWelcomeReplyAsync(
                _ctx.UserMessage,
                orderSummary,
                overview,
                _ctx.ConversationContext);
        }
        else
        {
            welcome = await _rag.GenerateWelcomeReplyAsync(_ctx.UserMessage, overview);
        }

        _ctx.TextMessages.Add(welcome);

        var payload = new
        {
            totalInStock = overview.TotalInStockProducts,
            priceRangeInr = overview.TotalInStockProducts > 0
                ? new { min = overview.MinPrice, max = overview.MaxPrice }
                : null,
            deliveryArea = _delivery.ServiceAreaLabel,
            servedPincodes = _delivery.GetServedPincodes(),
            categories = overview.Categories.Select(c => new
            {
                c.Name,
                c.ProductCount,
                priceRange = new { min = c.MinPrice, max = c.MaxPrice },
                highlights = c.SampleProducts.Select(p => new
                {
                    p.Name,
                    priceInr = p.Price,
                    p.ShortDescription
                })
            })
        };

        return JsonSerializer.Serialize(payload);
    }

    [KernelFunction("list_all_products")]
    [Description("FULL CATALOG LIST — all in-stock products with photos. Triggers: 'all products', 'full catalog', 'everything you have', 'show all', 'complete list', 'what products do you have'. Sends numbered list + media. Heavy — prefer search_products when customer has a preference.")]
    public async Task<string> ListAllProductsAsync(
        [Description("Max products to return (default 30)")] int limit = 30)
    {
        _ctx.RecordTool("list_all_products");
        var products = await _search.ListActiveProductsAsync(limit);
        return await BindProductsAndReturnJsonAsync(products, "list");
    }

    [KernelFunction("search_products")]
    [Description("PRIMARY GIFT SEARCH — best default for gift requests. Triggers: any description of what they want — occasion (Father's Day, birthday), recipient (wife, dad), style (romantic, premium), product type (hamper, mug). Examples: 'gift for my father', 'fathers day gift', 'something romantic under 2000', 'anniversary gift for wife'. Pass their words as query; add maxPrice when budget mentioned. Prefer this over asking clarifying questions when message has enough detail.")]
    public async Task<string> SearchProductsAsync(
        [Description("Customer's gift request in their own words")] string query,
        [Description("Maximum price in INR if customer stated a budget cap")] decimal? maxPrice = null,
        [Description("Category name only if customer explicitly named a category")] string? category = null,
        [Description("Max results (default 5, use 8 for broad requests)")] int limit = 5)
    {
        _ctx.RecordTool("search_products");
        var effectiveQuery = ResolveCustomerQuery(query);
        var (products, method) = await _search.SearchByCriteriaAsync(effectiveQuery, maxPrice, category, limit);
        _logger.LogInformation("SK search_products returned {Count} via {Method}", products.Count, method);
        return await BindProductsAndReturnJsonAsync(products, method, effectiveQuery);
    }

    [KernelFunction("filter_by_budget")]
    [Description("BUDGET SEARCH — when customer states a max price. Triggers: 'under 500', 'below 1000', 'within 2000', 'budget 1500', 'cheap gift'. Combines gift description with hard price cap in INR.")]
    public async Task<string> FilterByBudgetAsync(
        [Description("Gift description, e.g. birthday gift, hamper")] string query,
        [Description("Maximum price in INR")] decimal maxPrice,
        [Description("Max results (default 5)")] int limit = 5)
    {
        _ctx.RecordTool("filter_by_budget");
        var effectiveQuery = ResolveCustomerQuery(query);
        var (products, method) = await _search.SearchByCriteriaAsync(effectiveQuery, maxPrice, null, limit);
        return await BindProductsAndReturnJsonAsync(products, method, $"{effectiveQuery} under ₹{maxPrice:0}");
    }

    [KernelFunction("filter_by_occasion")]
    [Description("OCCASION BROWSE — when customer names an occasion. Triggers: birthday, anniversary, wedding, Father's Day, Mother's Day, Valentine, Diwali, Christmas, graduation, housewarming. Use even if budget not stated.")]
    public async Task<string> FilterByOccasionAsync(
        [Description("Occasion name as customer said it")] string occasion,
        [Description("Maximum price in INR if mentioned")] decimal? maxPrice = null,
        [Description("Max results (default 8)")] int limit = 8)
    {
        _ctx.RecordTool("filter_by_occasion");
        var effectiveQuery = ResolveCustomerQuery(occasion);
        var (products, method) = await _search.SearchByCriteriaAsync(effectiveQuery, maxPrice, null, limit);
        return await BindProductsAndReturnJsonAsync(products, method, _ctx.UserMessage.Length > effectiveQuery.Length ? _ctx.UserMessage : effectiveQuery);
    }

    [KernelFunction("search_gifts_for_recipient")]
    [Description("RECIPIENT-FOCUSED SEARCH — when customer says who the gift is for. Triggers: 'gift for my wife', 'something for dad', 'present for friend', 'colleague gift'. Combines recipient + optional occasion + optional budget into one search.")]
    public async Task<string> SearchGiftsForRecipientAsync(
        [Description("Recipient — wife, husband, father, mother, friend, colleague, kids, boss")] string recipient,
        [Description("Occasion if customer mentioned it — birthday, anniversary, thank you")] string? occasion = null,
        [Description("Max budget in INR if mentioned")] decimal? maxPrice = null,
        [Description("Max results (default 6)")] int limit = 6)
    {
        _ctx.RecordTool("search_gifts_for_recipient");
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(occasion))
        {
            parts.Add(occasion.Trim());
        }

        parts.Add("gift for");
        parts.Add(ResolveCustomerQuery(recipient));
        var query = string.Join(" ", parts);
        var (products, method) = await _search.SearchByCriteriaAsync(query, maxPrice, null, limit);
        return await BindProductsAndReturnJsonAsync(products, method, query);
    }

    [KernelFunction("browse_affordable_gifts")]
    [Description("BUDGET BROWSE — customer only gave a price cap without much else. Triggers: 'gifts under 500', 'anything below 1000', 'show cheap gifts', 'affordable options'. Shows variety within budget.")]
    public async Task<string> BrowseAffordableGiftsAsync(
        [Description("Maximum price in INR")] decimal maxPrice,
        [Description("Optional extra preference, e.g. hamper, personalized")] string? preference = null,
        [Description("Max results (default 8)")] int limit = 8)
    {
        _ctx.RecordTool("browse_affordable_gifts");
        var query = string.IsNullOrWhiteSpace(preference) ? "gift" : ResolveCustomerQuery(preference);
        var (products, method) = await _search.SearchByCriteriaAsync(query, maxPrice, null, limit);
        return await BindProductsAndReturnJsonAsync(products, method, $"{query} under ₹{maxPrice:0}");
    }

    [KernelFunction("refine_last_search")]
    [Description("REFINE PREVIOUS RESULTS — customer wants different options after a list was shown. Triggers: 'something cheaper', 'more premium', 'other options', 'different style', 'show more like this'. Builds on last search query.")]
    public async Task<string> RefineLastSearchAsync(
        [Description("What to change — cheaper, premium, different color, more options, under 1000")] string refinement,
        [Description("Max results (default 5)")] int limit = 5)
    {
        _ctx.RecordTool("refine_last_search");
        var baseQuery = !string.IsNullOrWhiteSpace(_ctx.Session.LastSearchQuery)
            ? _ctx.Session.LastSearchQuery
            : _ctx.UserMessage;
        var query = $"{baseQuery} {ResolveCustomerQuery(refinement)}".Trim();
        var (products, method) = await _search.SearchByCriteriaAsync(query, maxPrice: null, category: null, limit);
        return await BindProductsAndReturnJsonAsync(products, method, query);
    }

    [KernelFunction("get_similar_products")]
    [Description("SIMILAR ITEMS — 'something like #2', 'alternatives to item 1', 'more like the hamper'. Requires item number from last shown list.")]
    public async Task<string> GetSimilarProductsAsync(
        [Description("Item number from last results")] int itemNumber,
        [Description("Max results (default 5)")] int limit = 5)
    {
        _ctx.RecordTool("get_similar_products");
        if (!TryGetSearchItem(itemNumber, out var item))
        {
            return JsonSerializer.Serialize(new { success = false, message = "No product at that number. Search or list products first." });
        }

        var products = await _search.GetSimilarProductsAsync(item.ProductId, limit);
        return await BindProductsAndReturnJsonAsync(products, "similar", $"similar to {item.Name}");
    }

    [KernelFunction("compare_products")]
    [Description("COMPARE TWO ITEMS — 'compare 1 and 3', 'difference between #2 and #4', 'which is better 1 or 2'. Returns price, discount, stock, description side by side.")]
    public string CompareProducts(
        [Description("First item number")] int firstItemNumber,
        [Description("Second item number")] int secondItemNumber)
    {
        _ctx.RecordTool("compare_products");
        if (!TryGetSearchItem(firstItemNumber, out var first) || !TryGetSearchItem(secondItemNumber, out var second))
        {
            return JsonSerializer.Serialize(new { success = false, message = "Need two valid item numbers from the last list." });
        }

        return JsonSerializer.Serialize(new
        {
            success = true,
            first = MapCompareItem(first),
            second = MapCompareItem(second),
            priceDifference = first.Price - second.Price
        });
    }

    private static object MapCompareItem(SearchResultItemState item) => new
    {
        item.Index,
        item.Name,
        item.Sku,
        price = item.Price,
        listPrice = item.ListPrice,
        item.StockQuantity,
        item.Description
    };

    [KernelFunction("get_product_details")]
    [Description("FULL PRODUCT INFO for one item number from last list. Triggers: 'tell me about #2', 'details of item 1', 'more info on the mug', 'is #3 in stock'. Returns price, discount, stock, description. For photos or videos, call show_product_media with the same item number or product name.")]
    public string GetProductDetails(
        [Description("Item number from last results (1, 2, 3...)")] int itemNumber)
    {
        _ctx.RecordTool("get_product_details");
        if (!TryGetSearchItem(itemNumber, out var item))
        {
            return JsonSerializer.Serialize(new { success = false, message = "No product at that number. List or search products first." });
        }

        RememberFocusedProduct(item);

        var discount = item.ListPrice > item.Price && item.ListPrice > 0
            ? $"{Math.Round((1 - item.Price / item.ListPrice) * 100, 0):0}% off (was ₹{item.ListPrice:0})"
            : item.DiscountPercent is > 0
                ? $"{item.DiscountPercent:0}% off"
                : "no active offer on this item";

        return JsonSerializer.Serialize(new
        {
            success = true,
            number = item.Index,
            item.Name,
            item.Sku,
            sellPrice = item.Price,
            listPrice = item.ListPrice,
            discount,
            item.StockQuantity,
            item.Description,
            hasImage = !string.IsNullOrWhiteSpace(item.ImageUrl),
            hasVideo = !string.IsNullOrWhiteSpace(item.VideoUrl)
        });
    }

    [KernelFunction("remove_from_cart")]
    [Description("REMOVE FROM CART by cart line number (1 = first item in cart, NOT product list number). Triggers: 'remove item 1 from cart', 'delete line 2'.")]
    public string RemoveFromCart(
        [Description("Cart line number (1-based)")] int cartLineNumber)
    {
        _ctx.RecordTool("remove_from_cart");
        if (cartLineNumber < 1 || cartLineNumber > _ctx.Session.Cart.Count)
        {
            return JsonSerializer.Serialize(new { success = false, message = "Invalid cart line number." });
        }

        var removed = _ctx.Session.Cart[cartLineNumber - 1];
        _ctx.Session.Cart.RemoveAt(cartLineNumber - 1);

        return JsonSerializer.Serialize(new
        {
            success = true,
            removed = removed.Name,
            cartSummary = ProductResponseFormatter.FormatCartSummary(_ctx.Session)
        });
    }

    [KernelFunction("update_cart_quantity")]
    [Description("CHANGE CART QUANTITY. Triggers: 'make it 2', 'quantity 3 for line 1', 'change to 2 items'. Use quantity 0 to remove.")]
    public string UpdateCartQuantity(
        [Description("Cart line number (1-based)")] int cartLineNumber,
        [Description("New quantity (0 removes item)")] int quantity)
    {
        _ctx.RecordTool("update_cart_quantity");
        if (cartLineNumber < 1 || cartLineNumber > _ctx.Session.Cart.Count)
        {
            return JsonSerializer.Serialize(new { success = false, message = "Invalid cart line number." });
        }

        if (quantity <= 0)
        {
            var removed = _ctx.Session.Cart[cartLineNumber - 1];
            _ctx.Session.Cart.RemoveAt(cartLineNumber - 1);
            return JsonSerializer.Serialize(new
            {
                success = true,
                removed = removed.Name,
                cartSummary = ProductResponseFormatter.FormatCartSummary(_ctx.Session)
            });
        }

        _ctx.Session.Cart[cartLineNumber - 1].Quantity = quantity;

        return JsonSerializer.Serialize(new
        {
            success = true,
            updated = _ctx.Session.Cart[cartLineNumber - 1].Name,
            quantity,
            cartSummary = ProductResponseFormatter.FormatCartSummary(_ctx.Session)
        });
    }

    [KernelFunction("get_order_history")]
    [Description("ORDER HISTORY — recent orders with status and totals. Triggers: 'my orders', 'order history', 'past orders', 'what did I order before'.")]
    public async Task<string> GetOrderHistoryAsync(
        [Description("Max orders to return (default 3)")] int limit = 3)
    {
        _ctx.RecordTool("get_order_history");
        var orders = await _orders.GetRecentByPhoneAsync(_ctx.CustomerPhone, limit);

        if (orders.Count == 0)
        {
            _ctx.TextMessages.Add("You don't have any previous orders with us yet.");
            return JsonSerializer.Serialize(new { count = 0, message = "No previous orders found." });
        }

        var summaryLines = orders.Select(o =>
            $"• #{o.Id.ToString()[..8].ToUpper()} — {o.Status} — ₹{o.TotalAmount:0} ({o.CreatedAt:dd MMM yyyy})");
        _ctx.TextMessages.Add("Your recent orders:\n" + string.Join("\n", summaryLines));

        var payload = orders.Select(o => new
        {
            orderId = o.Id.ToString()[..8].ToUpper(),
            o.Status,
            o.TotalAmount,
            o.CreatedAt,
            items = o.Items.Select(i => new { i.ProductName, i.Quantity, i.UnitPrice }).ToList()
        }).ToList();

        return JsonSerializer.Serialize(new { count = payload.Count, orders = payload });
    }

    [KernelFunction("list_categories")]
    [Description("CATEGORY LIST — all shop categories. Triggers: 'what categories', 'types of gifts', 'what do you have besides X', 'browse categories'. Follow up with browse_by_category to show products.")]
    public async Task<string> ListCategoriesAsync()
    {
        _ctx.RecordTool("list_categories");
        var categories = await _categories.GetAllAsync();
        var payload = categories.Select(c => new { c.Id, c.Name, c.Description }).ToList();
        return JsonSerializer.Serialize(new { count = payload.Count, categories = payload });
    }

    [KernelFunction("view_cart")]
    [Description("SHOW CART — current items and total. Triggers: 'cart', 'my cart', 'what's in cart', 'cart total', 'review order'. Sends friendly formatted summary. During checkout, shows cart without repeating delivery prompts.")]
    public Task<string> ViewCartAsync()
    {
        _ctx.RecordTool("view_cart");

        if (_ctx.Session.Cart.Count == 0)
        {
            const string empty = "Your cart is empty. Tell me what gift you're looking for, or pick a number from the last list.";
            _ctx.TextMessages.Add(empty);
            return Task.FromResult(JsonSerializer.Serialize(new
            {
                itemCount = 0,
                total = 0m,
                summary = empty
            }));
        }

        var summary = ProductResponseFormatter.FormatCartSummary(_ctx.Session);
        var phase = ResolveCheckoutPhase();

        if (phase is "awaiting_delivery_address" or "awaiting_contact_phone" or "awaiting_payment_method")
        {
            var checkoutHint = phase switch
            {
                "awaiting_delivery_address" =>
                    $"{summary}\n\nWe'll place your order once delivery details are complete.",
                "awaiting_contact_phone" =>
                    $"{summary}\n\nReply with a contact phone or *SAME* to continue checkout.",
                _ =>
                    $"{summary}\n\nChoose COD or pay online when you're ready."
            };
            _ctx.TextMessages.Add(checkoutHint);

            return Task.FromResult(JsonSerializer.Serialize(new
            {
                itemCount = _ctx.Session.Cart.Count,
                total = _ctx.Session.Cart.Sum(i => i.UnitPrice * i.Quantity),
                summary,
                checkoutPhase = phase
            }));
        }

        return ViewCartWithRagAsync(summary);
    }

    private async Task<string> ViewCartWithRagAsync(string summary)
    {
        var reply = await _rag.GenerateCartViewReplyAsync(
            _ctx.UserMessage,
            summary,
            _ctx.ConversationContext);
        _ctx.TextMessages.Add(reply);

        return JsonSerializer.Serialize(new
        {
            itemCount = _ctx.Session.Cart.Count,
            total = _ctx.Session.Cart.Sum(i => i.UnitPrice * i.Quantity),
            summary
        });
    }

    [KernelFunction("add_to_cart")]
    [Description("ADD TO CART by item number from the LAST SHOWN product list (1, 2, 3…). Triggers: customer sends a number, 'add 2', 'I want item 1'. If only one product was shown, use itemNumber 1. Prefer add_to_cart_from_message when message is natural language.")]
    public async Task<string> AddToCart(
        [Description("Item number from last search/list results")] int itemNumber = 0)
    {
        _ctx.RecordTool("add_to_cart");

        SearchResultItemState item;
        var productReference = _ctx.ClassifiedIntent?.ProductReference;

        if (itemNumber <= 0
            && ProductReferenceResolver.TryResolve(productReference, _ctx.Session.LastSearchResults, out var resolved))
        {
            item = resolved;
            itemNumber = resolved.Index;
        }
        else if (itemNumber > 0 && TryGetSearchItem(itemNumber, out var byIndex))
        {
            item = byIndex;
        }
        else if (_ctx.Session.LastFocusedProductId is Guid focusedId
            && _ctx.Session.LastSearchResults.FirstOrDefault(r => r.ProductId == focusedId) is { } focused)
        {
            item = focused;
            itemNumber = focused.Index;
        }
        else
        {
            var hint = _ctx.Session.LastSearchResults.Count == 1
                ? $"Use itemNumber 1 for {_ctx.Session.LastSearchResults[0].Name}."
                : "Pass the item number from the last list (1, 2, 3…).";
            _ctx.TextMessages.Add(hint);
            return JsonSerializer.Serialize(new { success = false, message = hint });
        }

        if (_ctx.CartAddsThisTurn.Contains(itemNumber))
        {
            return JsonSerializer.Serialize(new
            {
                success = true,
                alreadyAdded = true,
                message = "Already added this item from the last tap."
            });
        }

        var inCartQty = _ctx.Session.Cart.Where(c => c.ProductId == item.ProductId).Sum(c => c.Quantity);
        if (item.StockQuantity <= inCartQty)
        {
            return JsonSerializer.Serialize(new
            {
                success = false,
                reason = "out_of_stock",
                message = $"Only {item.StockQuantity} available for {item.Name}."
            });
        }

        var existing = _ctx.Session.Cart.FirstOrDefault(c => c.ProductId == item.ProductId);
        if (existing is not null)
        {
            existing.Quantity++;
        }
        else
        {
            _ctx.Session.Cart.Add(new CartItemState
            {
                ProductId = item.ProductId,
                Name = item.Name,
                Quantity = 1,
                UnitPrice = item.Price
            });
        }

        _ctx.CartAddsThisTurn.Add(itemNumber);
        RememberFocusedProduct(item);

        var cartSummary = ProductResponseFormatter.FormatCartSummary(_ctx.Session);
        var reply = await _rag.GenerateCartAddReplyAsync(
            _ctx.UserMessage,
            item.Name,
            cartSummary,
            _ctx.ConversationContext);
        _ctx.TextMessages.Add(reply);

        return JsonSerializer.Serialize(new
        {
            success = true,
            added = item.Name,
            quantityAdded = 1,
            cartItemCount = _ctx.Session.Cart.Count,
            cartTotal = _ctx.Session.Cart.Sum(c => c.UnitPrice * c.Quantity),
            suggestedNextStep = "ask_checkout_or_continue_shopping",
            cartSummary
        });
    }

    [KernelFunction("add_to_cart_from_message")]
    [Description("ADD TO CART from natural language — resolves item from customer's words against last shown list. Triggers: 'first one', 'add the mug', 'I want #2', 'second option', 'the hamper one'. Use when message is not a plain number.")]
    public async Task<string> AddToCartFromMessageAsync(
        [Description("Customer message picking a product — defaults to latest message")] string? customerMessage = null)
    {
        _ctx.RecordTool("add_to_cart_from_message");
        var message = string.IsNullOrWhiteSpace(customerMessage) ? _ctx.UserMessage : customerMessage;

        if (_ctx.Session.LastSearchResults.Count == 0)
        {
            var hint = "Search for gifts first — then reply with the item number (1, 2, 3…) to add.";
            _ctx.TextMessages.Add(hint);
            return JsonSerializer.Serialize(new { success = false, message = hint });
        }

        if (_ctx.Session.LastSearchResults.Count == 1)
        {
            return await AddToCart(1);
        }

        if (ProductReferenceResolver.TryResolve(message, _ctx.Session.LastSearchResults, out var resolved))
        {
            return await AddToCart(resolved.Index);
        }

        var pickHint = "Reply with the item number from the last list (1, 2, 3…) or say 'first one' / product name.";
        _ctx.TextMessages.Add(pickHint);
        return JsonSerializer.Serialize(new { success = false, message = pickHint });
    }

    private string ResolveCustomerQuery(string toolQuery) =>
        string.IsNullOrWhiteSpace(toolQuery) ? _ctx.UserMessage : toolQuery.Trim();

    [KernelFunction("set_delivery_slot")]
    [Description("DELIVERY DATE & SLOT — before order confirm. Triggers: 'deliver tomorrow', 'Saturday morning', 'evening delivery on 2025-06-30'. Slot must be morning, afternoon, or evening.")]
    public string SetDeliverySlot(
        [Description("Delivery date yyyy-MM-dd")] string deliveryDate,
        [Description("morning, afternoon, or evening")] string slot)
    {
        _ctx.RecordTool("set_delivery_slot");
        if (!DateOnly.TryParse(deliveryDate, out var date) || date < DateOnly.FromDateTime(DateTime.UtcNow))
        {
            return JsonSerializer.Serialize(new { success = false, message = "Please provide a valid future date (yyyy-MM-dd)." });
        }

        var normalizedSlot = slot.Trim().ToLowerInvariant();
        if (normalizedSlot is not ("morning" or "afternoon" or "evening"))
        {
            return JsonSerializer.Serialize(new { success = false, message = "Slot must be morning, afternoon, or evening." });
        }

        _ctx.Session.Delivery.ExpectedDeliveryDate = date.ToString("yyyy-MM-dd");
        _ctx.Session.Delivery.DeliverySlot = normalizedSlot;

        return JsonSerializer.Serialize(new
        {
            success = true,
            date = _ctx.Session.Delivery.ExpectedDeliveryDate,
            slot = normalizedSlot,
            suggestedNextStep = _delivery.IsAddressReadyForOrder(_ctx.Session.Delivery) ? "confirm_order" : "set_delivery_address"
        });
    }

    [KernelFunction("set_gift_personalization")]
    [Description("GIFT MESSAGE / ENGRAVING — save personalization text on a cart item. Triggers: 'add message Happy Birthday', 'engrave name Rahul', 'gift note: love you'. Specify cart line or item number.")]
    public string SetGiftPersonalization(
        [Description("Personalization text")] string notes,
        [Description("Cart line number (1-based), optional")] int? cartLineNumber = null,
        [Description("Product number from last results, optional")] int? itemNumber = null)
    {
        _ctx.RecordTool("set_gift_personalization");
        if (string.IsNullOrWhiteSpace(notes))
        {
            return JsonSerializer.Serialize(new { success = false, message = "Personalization text is empty." });
        }

        if (cartLineNumber is > 0 && cartLineNumber <= _ctx.Session.Cart.Count)
        {
            _ctx.Session.Cart[cartLineNumber.Value - 1].PersonalizationNotes = notes.Trim();
            return JsonSerializer.Serialize(new
            {
                success = true,
                item = _ctx.Session.Cart[cartLineNumber.Value - 1].Name,
                notes = notes.Trim()
            });
        }

        if (itemNumber is > 0 && TryGetSearchItem(itemNumber.Value, out var searchItem))
        {
            var cartItem = _ctx.Session.Cart.FirstOrDefault(c => c.ProductId == searchItem.ProductId);
            if (cartItem is null)
            {
                return JsonSerializer.Serialize(new { success = false, message = "Add the item to cart first." });
            }

            cartItem.PersonalizationNotes = notes.Trim();
            return JsonSerializer.Serialize(new { success = true, item = cartItem.Name, notes = notes.Trim() });
        }

        return JsonSerializer.Serialize(new { success = false, message = "Specify cart line or item number." });
    }

    [KernelFunction("cancel_order")]
    [Description("CANCEL ORDER — by order ID prefix (first 8 chars shown to customer). Triggers: 'cancel order 6777C113', 'cancel my last order'. Only recent cancellable orders.")]
    public async Task<string> CancelOrderAsync(
        [Description("Order ID prefix e.g. 6777C113")] string orderIdPrefix)
    {
        _ctx.RecordTool("cancel_order");
        try
        {
            var order = await _orders.CancelRecentOrderAsync(_ctx.CustomerPhone, orderIdPrefix);
            if (order is null)
            {
                _ctx.TextMessages.Add("I couldn't find that order. Check the order number and try again.");
                return JsonSerializer.Serialize(new { success = false, message = "Order not found." });
            }

            var shortId = order.Id.ToString()[..8].ToUpper();
            _ctx.TextMessages.Add($"Order #{shortId} has been cancelled.");

            return JsonSerializer.Serialize(new
            {
                success = true,
                orderId = shortId,
                status = order.Status
            });
        }
        catch (Exception ex)
        {
            _ctx.TextMessages.Add(ex.Message);
            return JsonSerializer.Serialize(new { success = false, message = ex.Message });
        }
    }

    [KernelFunction("reorder_from_history")]
    [Description("REORDER — add all items from a past order back to cart. Triggers: 'order again', 'reorder 6777C113', 'same as last time'. Then proceed to checkout.")]
    public async Task<string> ReorderFromHistoryAsync(
        [Description("Order ID prefix from order history")] string orderIdPrefix)
    {
        _ctx.RecordTool("reorder_from_history");
        var items = await _orders.BuildReorderCartAsync(_ctx.CustomerPhone, orderIdPrefix);
        if (items.Count == 0)
        {
            return JsonSerializer.Serialize(new { success = false, message = "Could not reorder — order not found or items unavailable." });
        }

        _ctx.Session.Cart = items.ToList();
        return JsonSerializer.Serialize(new
        {
            success = true,
            itemCount = items.Count,
            cartSummary = ProductResponseFormatter.FormatCartSummary(_ctx.Session),
            suggestedNextStep = "set_delivery_address"
        });
    }

    [KernelFunction("check_pincode")]
    [Description("PINCODE CHECK — do we deliver here? Triggers: customer sends 6-digit pincode, 'do you deliver to 560001', 'is my area served'. Use before or during checkout.")]
    public string CheckPincode(
        [Description("6-digit Indian pincode")] string pincode)
    {
        _ctx.RecordTool("check_pincode");
        var check = _delivery.CheckPincode(pincode);
        return JsonSerializer.Serialize(new
        {
            check.IsValidFormat,
            check.IsServed,
            pincode = check.NormalizedPincode,
            check.Message,
            serviceArea = _delivery.ServiceAreaLabel,
            servedPincodes = _delivery.GetServedPincodes()
        });
    }

    [KernelFunction("list_service_areas")]
    [Description("List pincodes and areas we deliver to. Use when customer asks where you deliver, service area, or delivery locations.")]
    public string ListServiceAreas()
    {
        _ctx.RecordTool("list_service_areas");
        var pincodes = _delivery.GetServedPincodes();
        _ctx.TextMessages.Add(
            $"We deliver in {_delivery.ServiceAreaLabel}: {string.Join(", ", pincodes)}");
        return JsonSerializer.Serialize(new
        {
            serviceArea = _delivery.ServiceAreaLabel,
            servedPincodes = pincodes
        });
    }

    [KernelFunction("get_shopping_help")]
    [Description("HELP MENU — explain capabilities. Triggers: 'help', 'menu', 'options', 'what can you do', 'how does this work', 'commands'.")]
    public string GetShoppingHelp()
    {
        _ctx.RecordTool("get_shopping_help");
        var help =
            "I can help you:\n" +
            "• Find gifts by occasion, budget, or description\n" +
            "• Show photos and details for products\n" +
            "• Manage your cart and checkout\n" +
            "• Check delivery pincodes\n" +
            "• View or reorder past orders\n\n" +
            "Tell me who the gift is for, or say *browse* to see categories.";
        _ctx.TextMessages.Add(help);
        return JsonSerializer.Serialize(new { success = true, message = help });
    }

    [KernelFunction("ask_gift_clarification")]
    [Description("ONLY when the message is just 'gift' or 'something nice' with NO recipient, occasion, or budget. NEVER use when customer named mother, father, wife, catalog, products, or any shopping request — use search or list functions instead.")]
    public async Task<string> AskGiftClarificationAsync(CancellationToken cancellationToken = default)
    {
        _ctx.RecordTool("ask_gift_clarification");
        var prompt =
            $"Customer said: \"{_ctx.UserMessage}\" — but did not specify who the gift is for, the occasion, or a budget. " +
            "Ask ONE warm clarifying question to help them shop. Do not list products or invent catalog items.";
        var reply = await _rag.GenerateConversationalReplyAsync(
            prompt,
            _ctx.ConversationContext,
            catalogContext: null,
            ConversationReplyScenario.GeneralChat,
            cancellationToken);
        if (!string.IsNullOrWhiteSpace(reply))
        {
            _ctx.TextMessages.Add(reply.Trim());
        }
        else
        {
            _ctx.TextMessages.Add(
                "I'd love to help! Who is the gift for, what's the occasion, and do you have a budget in mind? (e.g. birthday gift for my wife under ₹1500)");
        }

        return JsonSerializer.Serialize(new { success = true, clarified = true });
    }

    [KernelFunction("send_conversational_reply")]
    [Description("ONLY for thanks, goodbye, or brief warmth. NEVER for photos/videos/images, product questions, gift search, or when customer asks where media is — use show_product_media or resend_last_search_media instead.")]
    public async Task<string> SendConversationalReplyAsync(CancellationToken cancellationToken = default)
    {
        _ctx.RecordTool("send_conversational_reply");
        var reply = await _rag.GenerateConversationalReplyAsync(
            _ctx.UserMessage,
            _ctx.ConversationContext,
            catalogContext: null,
            ConversationReplyScenario.GeneralChat,
            cancellationToken);
        if (!string.IsNullOrWhiteSpace(reply))
        {
            _ctx.TextMessages.Add(reply.Trim());
        }

        return JsonSerializer.Serialize(new { success = true, sent = !string.IsNullOrWhiteSpace(reply) });
    }

    [KernelFunction("redirect_off_topic")]
    [Description("OFF-TOPIC REDIRECT — weather, news, jokes, homework, politics, medical/legal, general knowledge. Politely decline and redirect to gift shopping. Do NOT answer the off-topic question.")]
    public async Task<string> RedirectOffTopicAsync(CancellationToken cancellationToken = default)
    {
        _ctx.RecordTool("redirect_off_topic");
        var reply = await _rag.GenerateConversationalReplyAsync(
            _ctx.UserMessage,
            _ctx.ConversationContext,
            catalogContext: null,
            ConversationReplyScenario.OffTopic,
            cancellationToken);
        if (!string.IsNullOrWhiteSpace(reply))
        {
            _ctx.TextMessages.Add(reply.Trim());
        }

        return JsonSerializer.Serialize(new { success = true, sent = !string.IsNullOrWhiteSpace(reply) });
    }

    [KernelFunction("answer_product_question")]
    [Description("PRODUCT Q&A on ONE item from the last shown list — price, discount, stock, material, size without new search. Triggers: 'how much is #2', 'any discount on item 1', 'is the mug in stock'. Resolves the item from the question; if ambiguous, ask which item. For photos/videos use show_product_media.")]
    public async Task<string> AnswerProductQuestionAsync(
        [Description("The customer's question about shown products")] string question,
        CancellationToken cancellationToken = default)
    {
        _ctx.RecordTool("answer_product_question");
        if (_ctx.Session.LastSearchResults.Count == 0)
        {
            var hint = "Search or browse products first, then I can answer questions about those items.";
            _ctx.TextMessages.Add(hint);
            return JsonSerializer.Serialize(new { success = false, message = hint });
        }

        var effectiveQuestion = string.IsNullOrWhiteSpace(question) ? _ctx.UserMessage : question;

        if (MediaRequestHelper.IsMediaRequest(effectiveQuestion))
        {
            return await ShowProductMediaAsync(0, effectiveQuestion, "all");
        }

        SearchResultItemState? focused = null;

        if (ProductReferenceResolver.TryResolve(effectiveQuestion, _ctx.Session.LastSearchResults, out var resolved))
        {
            focused = resolved;
        }
        else if (_ctx.Session.LastSearchResults.Count == 1)
        {
            focused = _ctx.Session.LastSearchResults[0];
        }

        if (focused is null)
        {
            var hint = "Which item do you mean? Reply with the number or name from the last list (e.g. #2 or the mug).";
            _ctx.TextMessages.Add(hint);
            return JsonSerializer.Serialize(new { success = false, message = hint, itemCount = _ctx.Session.LastSearchResults.Count });
        }

        var item = focused;
        RememberFocusedProduct(item);
        var catalogContext =
            $"{item.Index}. {item.Name} — ₹{item.Price:0}, stock {item.StockQuantity}. {item.Description}";

        var reply = await _rag.GenerateConversationalReplyAsync(
            effectiveQuestion,
            _ctx.ConversationContext,
            catalogContext,
            ConversationReplyScenario.ProductQuestion,
            cancellationToken);
        if (!string.IsNullOrWhiteSpace(reply))
        {
            _ctx.TextMessages.Add(reply.Trim());
        }

        return JsonSerializer.Serialize(new
        {
            success = true,
            item = item.Name,
            itemNumber = item.Index,
            suggestMediaTool = "show_product_media"
        });
    }

    [KernelFunction("browse_by_category")]
    [Description("CATEGORY BROWSE — show products in one category. Triggers: 'show hampers', 'chocolates category', 'browse flowers', 'gifts in personalized section'. Call list_categories first if unsure of category names.")]
    public async Task<string> BrowseByCategoryAsync(
        [Description("Category name")] string categoryName,
        [Description("Max results (default 8)")] int limit = 8)
    {
        _ctx.RecordTool("browse_by_category");
        var effectiveCategory = ResolveCustomerQuery(categoryName);
        var (products, method) = await _search.SearchByCriteriaAsync(
            effectiveCategory, maxPrice: null, category: effectiveCategory, limit);
        return await BindProductsAndReturnJsonAsync(products, method, effectiveCategory);
    }

    [KernelFunction("start_checkout")]
    [Description("START CHECKOUT — main checkout entry. Triggers: 'checkout', 'place order', 'buy now', 'proceed', 'confirm purchase', 'I want to order'. Reviews cart, prompts for missing delivery address or payment. If already in checkout, continues from the current step without repeating the cart.")]
    public async Task<string> StartCheckoutAsync()
    {
        _ctx.RecordTool("start_checkout");
        if (_ctx.Session.Cart.Count == 0)
        {
            var empty = "Your cart is empty. Tell me what gift you're looking for, or pick a number from the last list to add.";
            _ctx.TextMessages.Add(empty);
            return JsonSerializer.Serialize(new { success = false, reason = "empty_cart", message = empty });
        }

        var phase = ResolveCheckoutPhase();

        if (phase == "awaiting_delivery_address")
        {
            _ctx.TextMessages.Add(CheckoutPrompts.BuildDeliveryDetailsPrompt(_delivery));
            return JsonSerializer.Serialize(new
            {
                success = false,
                reason = "awaiting_delivery_address",
                suggestedNextStep = "set_delivery_address_from_message"
            });
        }

        if (phase == "awaiting_contact_phone")
        {
            _ctx.TextMessages.Add(CheckoutPrompts.BuildContactPhonePrompt(_ctx.CustomerPhone));
            return JsonSerializer.Serialize(new
            {
                success = false,
                reason = "awaiting_contact_phone",
                suggestedNextStep = "set_contact_phone"
            });
        }

        if (phase == "awaiting_payment_method")
        {
            var cartTotal = _ctx.Session.Cart.Sum(i => i.UnitPrice * i.Quantity);
            _ctx.TextMessages.Add(CheckoutPrompts.BuildPaymentMethodPrompt(cartTotal));
            return JsonSerializer.Serialize(new
            {
                success = false,
                reason = "awaiting_payment_method",
                suggestedNextStep = "select_payment_method"
            });
        }

        var summary = ProductResponseFormatter.FormatCartSummary(_ctx.Session);
        var cartReply = await _rag.GenerateCartViewReplyAsync(
            _ctx.UserMessage, summary, _ctx.ConversationContext);
        _ctx.TextMessages.Add(cartReply);

        if (!_delivery.IsAddressReadyForOrder(_ctx.Session.Delivery))
        {
            _ctx.TextMessages.Add(CheckoutPrompts.BuildDeliveryDetailsPrompt(_delivery));
            return JsonSerializer.Serialize(new
            {
                success = false,
                reason = "awaiting_delivery_address",
                suggestedNextStep = "set_delivery_address_from_message"
            });
        }

        return await ConfirmOrderAsync();
    }

    [KernelFunction("get_checkout_status")]
    [Description("CHECKOUT PROGRESS — where is the customer in checkout? Triggers: 'what's next', 'where am I', 'checkout status', 'what do you need from me'. Explains cart, delivery, phone, payment steps remaining.")]
    public string GetCheckoutStatus()
    {
        _ctx.RecordTool("get_checkout_status");
        var phase = ResolveCheckoutPhase();
        var cartTotal = _ctx.Session.Cart.Sum(i => i.UnitPrice * i.Quantity);

        string statusMessage;
        switch (phase)
        {
            case "awaiting_payment_method":
                statusMessage = $"Your cart has {_ctx.Session.Cart.Count} item(s) totalling ₹{cartTotal:0}. Delivery details are saved — please choose COD or pay online.";
                break;
            case "awaiting_contact_phone":
                statusMessage = $"Address saved. Cart total ₹{cartTotal:0}. I still need a contact phone for delivery — reply with a 10-digit mobile or *SAME* for this WhatsApp number.";
                break;
            case "awaiting_delivery_address":
                statusMessage = _ctx.Session.Cart.Count > 0
                    ? $"Cart ready (₹{cartTotal:0}, {_ctx.Session.Cart.Count} item(s)). Please share delivery details: recipient name, full address, city, and 6-digit pincode."
                    : "Your cart is empty — find a gift first, then say checkout.";
                break;
            case "ready_to_confirm_order":
                statusMessage = $"Ready to place your order — ₹{cartTotal:0}. Say *checkout* or confirm and I'll proceed to payment.";
                break;
            default:
                statusMessage = _ctx.Session.Cart.Count > 0
                    ? $"Browsing — cart has {_ctx.Session.Cart.Count} item(s), ₹{cartTotal:0}. Say checkout when ready, or keep shopping."
                    : "Browsing — tell me who the gift is for or what occasion, and I'll find options.";
                break;
        }

        _ctx.TextMessages.Add(statusMessage);

        if (phase == "awaiting_delivery_address" && _ctx.Session.Cart.Count > 0)
        {
            _ctx.TextMessages.Add(CheckoutPrompts.BuildDeliveryDetailsPrompt(_delivery));
        }

        return JsonSerializer.Serialize(new
        {
            checkoutPhase = phase,
            cartItemCount = _ctx.Session.Cart.Count,
            cartTotalInr = cartTotal,
            suggestedTools = SuggestToolsForPhase(phase)
        });
    }

    [KernelFunction("get_order_status")]
    [Description("TRACK ONE ORDER — status, tracking ID, and admin update notes. Triggers: 'where is my order', 'tracking id', 'track order 70B5351C', 'status of my last order'. Omit orderIdPrefix to use the most recent order. Use get_order_history if they want a list of all orders.")]
    public async Task<string> GetOrderStatusAsync(
        [Description("Order ID prefix — first 8 characters, e.g. 70B5351C. Leave empty for latest order.")] string orderIdPrefix = "")
    {
        _ctx.RecordTool("get_order_status");
        var orders = await _orders.GetRecentByPhoneAsync(_ctx.CustomerPhone, 10);

        if (orders.Count == 0)
        {
            _ctx.TextMessages.Add("You don't have any orders with us yet.");
            return JsonSerializer.Serialize(new { success = false, message = "No orders found." });
        }

        var normalized = orderIdPrefix.Trim().TrimStart('#').ToUpperInvariant();
        OrderDto? match = string.IsNullOrWhiteSpace(normalized)
            ? orders[0]
            : orders.FirstOrDefault(o =>
                o.Id.ToString()[..8].Equals(normalized, StringComparison.OrdinalIgnoreCase)
                || o.Id.ToString().StartsWith(normalized, StringComparison.OrdinalIgnoreCase));

        if (match is null)
        {
            _ctx.TextMessages.Add("I couldn't find that order. Check the order number or say *my orders* to see recent ones.");
            return JsonSerializer.Serialize(new { success = false, message = "Order not found." });
        }

        var shortId = match.Id.ToString()[..8].ToUpper();
        var statusLine = OrderSummaryFormatter.FormatWhatsAppOrderStatus(match);
        _ctx.TextMessages.Add(statusLine);

        var latestComment = match.StatusUpdates.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u.Comment))?.Comment;

        return JsonSerializer.Serialize(new
        {
            success = true,
            orderId = shortId,
            match.Status,
            match.TotalAmount,
            match.CreatedAt,
            trackingId = match.TrackingId,
            latestComment,
            match.ExpectedDeliveryDate
        });
    }

    [KernelFunction("set_delivery_address_from_message")]
    [Description("PARSE DELIVERY ADDRESS from one WhatsApp message during checkout. Triggers: customer sends name + street + city + pincode together. NEVER use for gift search. NEVER call search_products when cart has items and message looks like an address.")]
    public async Task<string> SetDeliveryAddressFromMessageAsync(
        [Description("Customer's full message with delivery details")] string customerMessage)
    {
        _ctx.RecordTool("set_delivery_address_from_message");

        if (_ctx.Session.Cart.Count == 0)
        {
            return JsonSerializer.Serialize(new { success = false, message = "Cart is empty — add items before setting delivery address." });
        }

        var message = string.IsNullOrWhiteSpace(customerMessage) ? _ctx.UserMessage : customerMessage;
        var parsed = await _addressParser.ParseAsync(message);
        if (parsed is null || !parsed.HasMinimumFields)
        {
            var parseError =
                "I couldn't read the delivery details. Please send in one message:\n" +
                "1. Recipient name\n2. Full address\n3. City\n4. 6-digit pincode\n5. Contact phone (10-digit mobile)";
            _ctx.TextMessages.Add(parseError);
            return JsonSerializer.Serialize(new
            {
                success = false,
                message = parseError
            });
        }

        var result = ApplyParsedDelivery(parsed);
        if (_delivery.IsAddressReadyForOrder(_ctx.Session.Delivery))
        {
            await ConfirmOrderAsync();
        }

        return result;
    }

    [KernelFunction("set_delivery_address")]
    [Description("STRUCTURED DELIVERY ADDRESS — when you can extract separate fields. Prefer set_delivery_address_from_message for one natural WhatsApp message. Pincode must be in service area.")]
    public string SetDeliveryAddress(
        [Description("Recipient full name")] string recipientName,
        [Description("House/flat, street, area")] string addressLine,
        [Description("City")] string city,
        [Description("6-digit pincode")] string pincode,
        [Description("10-digit contact mobile for delivery")] string contactPhone,
        [Description("Landmark, optional")] string? landmark = null)
    {
        _ctx.RecordTool("set_delivery_address");
        var check = _delivery.CheckPincode(pincode);
        if (!check.IsValidFormat)
        {
            return JsonSerializer.Serialize(new { success = false, reason = "invalid_pincode", check.Message });
        }

        if (!check.IsServed)
        {
            return JsonSerializer.Serialize(new
            {
                success = false,
                reason = "unserved_pincode",
                pincode = check.NormalizedPincode,
                check.Message,
                serviceArea = _delivery.ServiceAreaLabel,
                servedPincodes = _delivery.GetServedPincodes()
            });
        }

        _ctx.Session.Delivery = new DeliveryAddressState
        {
            RecipientName = recipientName.Trim(),
            AddressLine = addressLine.Trim(),
            City = city.Trim(),
            Pincode = check.NormalizedPincode,
            Landmark = string.IsNullOrWhiteSpace(landmark) ? null : landmark.Trim(),
            ContactPhone = ResolveContactPhone(contactPhone),
            ExpectedDeliveryDate = _ctx.Session.Delivery.ExpectedDeliveryDate,
            DeliverySlot = _ctx.Session.Delivery.DeliverySlot
        };

        if (string.IsNullOrWhiteSpace(_ctx.Session.Delivery.ContactPhone))
        {
            _ctx.TextMessages.Add(CheckoutPrompts.BuildContactPhonePrompt(_ctx.CustomerPhone));
            return JsonSerializer.Serialize(new
            {
                success = true,
                message = "Address saved; contact phone still needed.",
                suggestedNextStep = "set_contact_phone"
            });
        }

        _ctx.TextMessages.Add(
            $"Delivery saved for {recipientName.Trim()} — {city.Trim()}, {check.NormalizedPincode}.\n" +
            "Reply *checkout* or say confirm to place your order.");

        return JsonSerializer.Serialize(new
        {
            success = true,
            message = "Delivery address saved.",
            delivery = ProductResponseFormatter.FormatDeliverySummary(_ctx.Session.Delivery),
            suggestedNextStep = "confirm_order"
        });
    }

    private string ApplyParsedDelivery(ParsedDeliveryAddress parsed)
    {
        var check = _delivery.CheckPincode(parsed.Pincode);
        if (!check.IsValidFormat)
        {
            _ctx.TextMessages.Add(check.Message);
            return JsonSerializer.Serialize(new { success = false, reason = "invalid_pincode", check.Message });
        }

        if (!check.IsServed)
        {
            var unserved =
                $"{check.Message}\nWe deliver in {_delivery.ServiceAreaLabel}: {string.Join(", ", _delivery.GetServedPincodes())}";
            _ctx.TextMessages.Add(unserved);
            return JsonSerializer.Serialize(new
            {
                success = false,
                reason = "unserved_pincode",
                pincode = check.NormalizedPincode,
                check.Message,
                serviceArea = _delivery.ServiceAreaLabel,
                servedPincodes = _delivery.GetServedPincodes()
            });
        }

        _ctx.Session.Delivery = new DeliveryAddressState
        {
            RecipientName = parsed.RecipientName.Trim(),
            AddressLine = parsed.AddressLine.Trim(),
            City = parsed.City.Trim(),
            Pincode = check.NormalizedPincode,
            Landmark = string.IsNullOrWhiteSpace(parsed.Landmark) ? null : parsed.Landmark.Trim(),
            ContactPhone = ResolveContactPhone(parsed.ContactPhone),
            ExpectedDeliveryDate = _ctx.Session.Delivery.ExpectedDeliveryDate,
            DeliverySlot = _ctx.Session.Delivery.DeliverySlot
        };

        if (string.IsNullOrWhiteSpace(_ctx.Session.Delivery.ContactPhone))
        {
            _ctx.TextMessages.Add(CheckoutPrompts.BuildContactPhonePrompt(_ctx.CustomerPhone));
            return JsonSerializer.Serialize(new
            {
                success = true,
                message = "Delivery address saved; contact phone still needed.",
                delivery = ProductResponseFormatter.FormatDeliverySummary(_ctx.Session.Delivery),
                suggestedNextStep = "set_contact_phone"
            });
        }

        _ctx.TextMessages.Add(
            $"Delivery saved for {parsed.RecipientName.Trim()} — {parsed.City.Trim()}, {check.NormalizedPincode}.");

        return JsonSerializer.Serialize(new
        {
            success = true,
            message = "Delivery address saved.",
            delivery = ProductResponseFormatter.FormatDeliverySummary(_ctx.Session.Delivery),
            suggestedNextStep = "confirm_order"
        });
    }

    [KernelFunction("get_delivery_address")]
    [Description("VIEW SAVED DELIVERY ADDRESS — triggers: 'what address do you have', 'show delivery details', 'where are you delivering'. Returns saved address and whether it's complete.")]
    public string GetDeliveryAddress()
    {
        _ctx.RecordTool("get_delivery_address");
        if (!_ctx.Session.Delivery.HasAnyField)
        {
            return JsonSerializer.Serialize(new { saved = false, message = "No delivery address yet." });
        }

        var ready = _delivery.IsAddressReadyForOrder(_ctx.Session.Delivery);
        return JsonSerializer.Serialize(new
        {
            saved = true,
            readyForOrder = ready,
            delivery = ProductResponseFormatter.FormatDeliverySummary(_ctx.Session.Delivery),
            pincodeServed = ready || _delivery.CheckPincode(_ctx.Session.Delivery.Pincode).IsServed
        });
    }

    [KernelFunction("confirm_order")]
    [Description("CONFIRM & REQUEST PAYMENT — after delivery address is complete. Shows payment method buttons (COD / pay online). Use after start_checkout when address ready, or when customer confirms after giving address. Prefer start_checkout as entry point.")]
    public Task<string> ConfirmOrderAsync()
    {
        _ctx.RecordTool("confirm_order");
        if (_ctx.Session.Cart.Count == 0)
        {
            return Task.FromResult(JsonSerializer.Serialize(new { success = false, reason = "empty_cart", message = "Cart is empty." }));
        }

        if (!_delivery.IsAddressReadyForOrder(_ctx.Session.Delivery))
        {
            var pincodeOnly = _ctx.Session.Delivery.Pincode;
            if (!string.IsNullOrWhiteSpace(pincodeOnly))
            {
                var check = _delivery.CheckPincode(pincodeOnly);
                if (check.IsValidFormat && !check.IsServed)
                {
                    return Task.FromResult(JsonSerializer.Serialize(new
                    {
                        success = false,
                        reason = "unserved_pincode",
                        pincode = check.NormalizedPincode,
                        message = check.Message,
                        servedPincodes = _delivery.GetServedPincodes()
                    }));
                }
            }

            _ctx.TextMessages.Add(CheckoutPrompts.BuildDeliveryDetailsPrompt(_delivery));

            return Task.FromResult(JsonSerializer.Serialize(new
            {
                success = false,
                reason = "missing_delivery_address",
                message = "Need recipient name, full address, city, and a pincode we deliver to.",
                serviceArea = _delivery.ServiceAreaLabel,
                servedPincodes = _delivery.GetServedPincodes(),
                suggestedNextStep = "set_delivery_address_from_message"
            }));
        }

        if (_ctx.Session.AwaitingPaymentMethod)
        {
            return Task.FromResult(JsonSerializer.Serialize(new
            {
                success = false,
                reason = "awaiting_payment_method",
                message = "Waiting for customer to choose COD or pay online.",
                suggestedNextStep = "select_payment_method"
            }));
        }

        var cartTotal = _ctx.Session.Cart.Sum(i => i.UnitPrice * i.Quantity);
        _ctx.Session.AwaitingPaymentMethod = true;
        _ctx.TextMessages.Add(CheckoutPrompts.BuildPaymentMethodPrompt(cartTotal));
        _ctx.ButtonMessages.Add((
            "Choose payment method",
            [
                ("pay_cod", "Cash on delivery"),
                ("pay_online", "Pay online")
            ]));

        return Task.FromResult(JsonSerializer.Serialize(new
        {
            success = false,
            reason = "awaiting_payment_method",
            total = cartTotal,
            message = "Ask customer to choose COD or pay online before placing the order.",
            suggestedNextStep = "select_payment_method"
        }));
    }

    [KernelFunction("clear_cart")]
    [Description("EMPTY CART ONLY — removes all cart items but keeps conversation context. Triggers: 'clear cart', 'empty cart'. NOT the same as reset_conversation / start over.")]
    public async Task<string> ClearCartAsync()
    {
        _ctx.RecordTool("clear_cart");
        var hadItems = _ctx.Session.Cart.Count > 0;
        _ctx.Session.Cart.Clear();
        _ctx.Session.LastSearchResults.Clear();
        _ctx.CartAddsThisTurn.Clear();

        var reply = await _rag.GenerateCartClearReplyAsync(
            _ctx.UserMessage,
            hadItems,
            _ctx.ConversationContext);
        _ctx.TextMessages.Add(reply);

        return JsonSerializer.Serialize(new { success = true, hadItems, message = "Cart cleared." });
    }

    [KernelFunction("reset_conversation")]
    [Description("FULL RESET — start over, main menu, new conversation. Clears cart, delivery, and browsing. Triggers: 'start over', 'reset', 'begin again', 'main menu', or the Start over quick-action button (start_over). NOT the same as clear_cart.")]
    public async Task<string> ResetConversationAsync(CancellationToken cancellationToken = default)
    {
        _ctx.RecordTool("reset_conversation");
        var hadCart = _ctx.Session.Cart.Count > 0
            || _ctx.Session.LastSearchResults.Count > 0
            || _ctx.Session.Delivery.HasAnyField;

        _ctx.Session.Cart.Clear();
        _ctx.Session.LastSearchResults.Clear();
        _ctx.Session.Delivery = new DeliveryAddressState();
        _ctx.CartAddsThisTurn.Clear();
        _ctx.ResetProductDisplay();

        if (_ctx.ConversationId.HasValue)
        {
            await _sessions.StartFreshSessionByConversationIdAsync(
                _ctx.ConversationId.Value, cancellationToken: cancellationToken);
        }

        var reply = await _rag.GenerateSessionResetReplyAsync(
            _ctx.UserMessage,
            hadCart,
            cancellationToken);
        _ctx.TextMessages.Add(reply);

        return JsonSerializer.Serialize(new
        {
            success = true,
            reset = true,
            hadCart,
            message = "Conversation reset — fresh session started."
        });
    }

    [KernelFunction("show_product_photo")]
    [Description("Legacy alias — prefer show_product_media. Sends photo/video for one item by number.")]
    public Task<string> ShowProductPhoto(
        [Description("Item number (default 1)")] int itemNumber = 1)
        => ShowProductMediaAsync(itemNumber, null, "auto");

    [KernelFunction("show_product_media")]
    [Description("SEND PRODUCT PHOTO AND/OR VIDEO — REQUIRED for any image/video/photo request. Triggers: 'show images', 'photo of truffle', 'where are the pictures', 'I don't see them', 'share in chat'. Resolves by item number, product name, last focused product, or cart item. Never claim media was sent without calling this.")]
    public Task<string> ShowProductMedia(
        [Description("Item number from last list (0 = resolve from productReference or message)")] int itemNumber = 0,
        [Description("Product name or phrase, e.g. dark chocolate truffle — optional if itemNumber set")] string? productReference = null,
        [Description("auto, video, image, or all — use all when customer asks for images/photos; video for 'show video'")] string mediaType = "auto")
        => ShowProductMediaAsync(itemNumber, productReference, mediaType);

    private async Task<string> ShowProductMediaAsync(
        int itemNumber,
        string? productReference,
        string mediaType)
    {
        _ctx.RecordTool("show_product_media");

        var item = await ResolveSearchItemAsync(itemNumber, productReference);
        if (item is null)
        {
            var hint = _ctx.Session.LastSearchResults.Count == 0 && _ctx.Session.Cart.Count == 0
                ? "Search for gifts first, then ask for photos or videos."
                : "Tell me the product name (e.g. dark chocolate truffle) or item number from the last list.";
            _ctx.TextMessages.Add(hint);
            return JsonSerializer.Serialize(new { success = false, message = hint });
        }

        RememberFocusedProduct(item);

        var imagesBefore = _ctx.Images.Count;
        var videosBefore = _ctx.Videos.Count;
        var caption = ProductResponseFormatter.FormatSearchResultCaption(item);
        var normalizedType = mediaType.Trim().ToLowerInvariant();
        var wantsAll = normalizedType is "all" or "both"
            || MediaRequestHelper.IsMediaRequest(productReference ?? _ctx.UserMessage);

        if (wantsAll)
        {
            ProductMediaHelper.QueueSearchResultMediaAll(item, caption, _ctx.Images, _ctx.Videos, _ctx.TextMessages);
        }
        else if (normalizedType is "video")
        {
            QueueVideoOnly(item, caption);
        }
        else if (normalizedType is "image" or "photo")
        {
            QueueImageOnly(item, caption);
        }
        else
        {
            ProductMediaHelper.QueueSearchResultMediaAll(item, caption, _ctx.Images, _ctx.Videos, _ctx.TextMessages);
        }

        var newImages = _ctx.Images.Count - imagesBefore;
        var newVideos = _ctx.Videos.Count - videosBefore;
        if (newImages == 0 && newVideos == 0)
        {
            var issue = WhatsAppMediaUrlHelper.DescribeMediaIssue(item.ImageUrl, item.VideoUrl);
            var failure = string.IsNullOrWhiteSpace(issue)
                ? $"{item.Name}: no WhatsApp-compatible photo or video is available for this item right now."
                : $"{item.Name}: media could not be delivered on WhatsApp — {issue}";
            _ctx.TextMessages.Add(failure);
            return JsonSerializer.Serialize(new { success = false, item = item.Name, message = failure });
        }

        return JsonSerializer.Serialize(new
        {
            success = true,
            item = item.Name,
            itemNumber = item.Index,
            imagesQueued = newImages,
            videosQueued = newVideos
        });
    }

    [KernelFunction("resend_last_search_media")]
    [Description("RESEND ALL MEDIA from the last product list — use when customer says they don't see images/videos, attachments missing, or 'where are the pictures'. Re-sends every photo/video from last search results.")]
    public async Task<string> ResendLastSearchMediaAsync()
    {
        _ctx.RecordTool("resend_last_search_media");
        var result = await QueueAllLastSearchResultsMediaAsync(resend: true);
        return JsonSerializer.Serialize(result);
    }

    private void QueueVideoOnly(SearchResultItemState item, string caption)
    {
        var videoUrl = WhatsAppMediaUrlHelper.NormalizeVideoUrl(item.VideoUrl);
        if (!string.IsNullOrWhiteSpace(videoUrl))
        {
            _ctx.Videos.Add((videoUrl, caption));
            return;
        }

        _ctx.TextMessages.Add($"{item.Name}: no WhatsApp-compatible video available for this item.");
    }

    private void QueueImageOnly(SearchResultItemState item, string caption)
    {
        var imageUrl = WhatsAppMediaUrlHelper.NormalizeImageUrl(item.ImageUrl);
        if (!string.IsNullOrWhiteSpace(imageUrl))
        {
            _ctx.Images.Add((imageUrl, caption));
            return;
        }

        _ctx.TextMessages.Add($"{item.Name}: no WhatsApp-compatible photo available for this item.");
    }

    private void RememberFocusedProduct(SearchResultItemState item) =>
        _ctx.Session.LastFocusedProductId = item.ProductId;

    private async Task<SearchResultItemState?> ResolveSearchItemAsync(int itemNumber, string? productReference)
    {
        if (itemNumber > 0 && TryGetSearchItem(itemNumber, out var byIndex))
        {
            return await RefreshSearchItemMediaAsync(byIndex);
        }

        var reference = string.IsNullOrWhiteSpace(productReference) ? _ctx.UserMessage : productReference;
        if (ProductReferenceResolver.TryResolve(reference, _ctx.Session.LastSearchResults, out var resolved))
        {
            return await RefreshSearchItemMediaAsync(resolved);
        }

        if (_ctx.Session.LastSearchResults.Count == 1)
        {
            return await RefreshSearchItemMediaAsync(_ctx.Session.LastSearchResults[0]);
        }

        if (MediaRequestHelper.IsVagueProductReference(reference)
            && _ctx.Session.LastFocusedProductId is Guid focusedId)
        {
            var focused = await LoadSearchItemByProductIdAsync(focusedId);
            if (focused is not null)
            {
                return focused;
            }
        }

        if (ProductReferenceResolver.TryResolveFromCart(reference, _ctx.Session.Cart, out var cartItem))
        {
            return await LoadSearchItemByProductIdAsync(cartItem.ProductId);
        }

        if (_ctx.Session.Cart.Count == 1 && MediaRequestHelper.IsMediaRequest(reference))
        {
            return await LoadSearchItemByProductIdAsync(_ctx.Session.Cart[0].ProductId);
        }

        return null;
    }

    private async Task<SearchResultItemState?> LoadSearchItemByProductIdAsync(Guid productId)
    {
        var products = await _search.GetProductsByIdsAsync([productId]);
        if (products.Count == 0)
        {
            return null;
        }

        var state = ProductResponseFormatter.ToSearchResultState(products)[0];
        var fromList = _ctx.Session.LastSearchResults.FirstOrDefault(r => r.ProductId == productId);
        if (fromList is not null)
        {
            state.Index = fromList.Index;
        }

        return state;
    }

    private async Task<SearchResultItemState> RefreshSearchItemMediaAsync(SearchResultItemState item)
    {
        var fresh = await LoadSearchItemByProductIdAsync(item.ProductId);
        if (fresh is null)
        {
            return item;
        }

        fresh.Index = item.Index;
        return fresh;
    }

    [KernelFunction("show_all_last_results_media")]
    [Description("SEND ALL PHOTOS/VIDEOS from last shortlist. Triggers: 'show all with photos', 'pictures for all 5'. For 'can't see images' use resend_last_search_media.")]
    public async Task<string> ShowAllLastResultsMediaAsync()
    {
        _ctx.RecordTool("show_all_last_results_media");
        return JsonSerializer.Serialize(await QueueAllLastSearchResultsMediaAsync());
    }

    private async Task<object> QueueAllLastSearchResultsMediaAsync(bool resend = false)
    {
        var results = _ctx.Session.LastSearchResults;
        if (results.Count == 0)
        {
            _ctx.TextMessages.Add(
                "I haven't shown you a product shortlist yet. Tell me what gift you're looking for — e.g. romantic gift for my wife.");
            return new { success = false, message = "no_last_results", count = 0 };
        }

        _ctx.ProductsFound = results.Count;
        _ctx.TextMessages.Add(
            resend
                ? $"Resending photos and videos for all {results.Count} items from your last list:"
                : $"Here are all {results.Count} items from your last list — photos or videos where we have them:");

        var captionQuery = !string.IsNullOrWhiteSpace(_ctx.Session.LastSearchQuery)
            ? _ctx.Session.LastSearchQuery
            : _ctx.UserMessage;

        var products = await LoadProductsInResultOrderAsync(results);
        _ctx.Session.LastSearchResults = LastSearchResultsMediaHelper.RefreshMediaFromProducts(results, products);

        var captions = await LastSearchResultsMediaHelper.BuildCaptionsAsync(
            captionQuery, products, _rag, _ctx.ConversationContext);

        LastSearchResultsMediaHelper.QueueAllMedia(
            _ctx.Session.LastSearchResults, products, _ctx.Images, _ctx.Videos, _ctx.TextMessages, captions);

        return new { success = true, count = results.Count, scope = "last_search_results_only" };
    }

    private async Task<IReadOnlyList<Product>> LoadProductsInResultOrderAsync(
        IReadOnlyList<SearchResultItemState> results)
    {
        var byId = (await _search.GetProductsByIdsAsync(results.Select(r => r.ProductId).ToList()))
            .ToDictionary(p => p.Id);

        var ordered = new List<Product>();
        foreach (var result in results)
        {
            if (byId.TryGetValue(result.ProductId, out var product))
            {
                ordered.Add(product);
            }
        }

        return ordered;
    }

    private async Task<string> BindProductsAndReturnJsonAsync(
        IReadOnlyList<Product> products,
        string method,
        string? searchQuery = null)
    {
        _ctx.ResetProductDisplay();
        _ctx.ProductsFound = products.Count;
        _ctx.Session.LastSearchResults = ProductResponseFormatter.ToSearchResultState(products);

        var customerQuery = !string.IsNullOrWhiteSpace(searchQuery) ? searchQuery : _ctx.UserMessage;
        _ctx.Session.LastSearchQuery = customerQuery;
        _ctx.Session.LastResultsFromCatalogList = method == "list";
        var includeAllMedia = _ctx.ClassifiedIntent?.IncludeAllMedia == true;

        if (products.Count == 0)
        {
            _ctx.TextMessages.Add("No matching gifts in stock. Try a different search or tell me who the gift is for.");
            return JsonSerializer.Serialize(new { method, count = 0, products = Array.Empty<object>() });
        }

        var mediaSlice = GetMediaDisplaySlice(products, method, includeAllMedia);
        var needsRagIntro = method != "list" && !string.IsNullOrWhiteSpace(customerQuery);

        Task<string>? introTask = needsRagIntro
            ? _rag.GenerateSearchIntroAsync(customerQuery, products, _ctx.ConversationContext)
            : null;

        Task<IReadOnlyList<string>>? captionsTask = mediaSlice.Count > 0
            ? LastSearchResultsMediaHelper.BuildCaptionsAsync(
                customerQuery, mediaSlice, _rag, _ctx.ConversationContext)
            : null;

        Task<string>? selectionTask = products.Count >= 1
            ? _rag.GenerateProductSelectionPromptAsync(
                _ctx.UserMessage,
                products.Count,
                _ctx.Session.Cart.Count > 0,
                _ctx.ConversationContext,
                products.Select(p => p.Name).ToList())
            : null;

        await Task.WhenAll(
            introTask ?? Task.CompletedTask,
            captionsTask ?? Task.FromResult<IReadOnlyList<string>>([]),
            selectionTask ?? Task.CompletedTask);

        if (method == "list")
        {
            _ctx.TextMessages.Add(ProductResponseFormatter.FormatCatalogIntro(products.Count));
        }
        else if (needsRagIntro)
        {
            _ctx.TextMessages.Add(introTask!.Result);
        }
        else
        {
            _ctx.TextMessages.Add(ProductResponseFormatter.FormatSearchIntro(products.Count));
        }

        var captions = captionsTask?.Result ?? [];

        if (products.Count > 3)
        {
            foreach (var chunk in ProductResponseFormatter.SplitForWhatsApp(
                         ProductResponseFormatter.FormatCompactProductIndex(products)))
            {
                _ctx.TextMessages.Add(chunk);
            }

            QueueProductMediaWithCaptions(
                includeAllMedia ? products.ToList() : products.Take(3).ToList(),
                captions,
                skipAvailabilityNotes: includeAllMedia);
        }
        else if (method == "list")
        {
            _ctx.TextMessages.Add(ProductResponseFormatter.FormatProductListText(products));
            QueueProductMediaWithCaptions(products.ToList(), captions);
        }
        else
        {
            QueueProductMediaWithCaptions(
                products.ToList(),
                captions,
                skipAvailabilityNotes: includeAllMedia);
        }

        if (selectionTask is not null)
        {
            _ctx.TextMessages.Add(selectionTask.Result);
        }

        var items = products.Select((p, i) => new
        {
            number = i + 1,
            p.Name,
            p.Sku,
            price = p.GetEffectivePrice(),
            listPrice = p.ListPrice,
            discount = p.ListPrice > p.Price ? $"{Math.Round((1 - p.Price / p.ListPrice) * 100, 0):0}% off" : "none",
            stock = p.StockQuantity,
            category = p.Category,
            hasImage = !string.IsNullOrWhiteSpace(p.GetPrimaryImageUrl()),
            hasVideo = !string.IsNullOrWhiteSpace(p.GetPrimaryVideoUrl())
        }).ToList();

        return JsonSerializer.Serialize(new { method, count = products.Count, products = items });
    }

    private static List<Product> GetMediaDisplaySlice(
        IReadOnlyList<Product> products,
        string method,
        bool includeAllMedia)
    {
        if (products.Count > 3)
        {
            return (includeAllMedia ? products : products.Take(3)).ToList();
        }

        return products.ToList();
    }

    private async Task QueueProductMediaAsync(
        IReadOnlyList<Product> products,
        string customerQuery,
        bool includeAllMedia = false,
        bool skipAvailabilityNotes = false)
    {
        var displayCount = includeAllMedia ? products.Count : Math.Min(products.Count, 3);
        var slice = products.Take(displayCount).ToList();
        var captions = await LastSearchResultsMediaHelper.BuildCaptionsAsync(
            customerQuery, slice, _rag, _ctx.ConversationContext);

        QueueProductMediaWithCaptions(slice, captions, skipAvailabilityNotes);
    }

    private void QueueProductMediaWithCaptions(
        IReadOnlyList<Product> products,
        IReadOnlyList<string> captions,
        bool skipAvailabilityNotes = false)
    {
        for (var i = 0; i < products.Count; i++)
        {
            var caption = i < captions.Count && !string.IsNullOrWhiteSpace(captions[i])
                ? captions[i]
                : ProductResponseFormatter.FormatProductCaption(products[i], i + 1);

            QueueProductMediaItem(products[i], caption, skipAvailabilityNotes);
        }
    }

    private void QueueProductMediaItem(Product product, string caption, bool skipAvailabilityNotes = false)
    {
        ProductMediaHelper.QueueProductMedia(
            product, caption, _ctx.Images, _ctx.Videos, _ctx.TextMessages,
            skipAvailabilityNotes, sendTextWhenNoMedia: skipAvailabilityNotes);
    }

    private string ResolveContactPhone(string? parsedPhone)
    {
        if (!string.IsNullOrWhiteSpace(parsedPhone) && DeliveryPhoneHelper.TryParse(parsedPhone, out var fromParsed))
        {
            return fromParsed;
        }

        if (DeliveryPhoneHelper.IsSameAsWhatsAppRequest(parsedPhone ?? string.Empty))
        {
            return DeliveryPhoneHelper.NormalizeWhatsAppNumber(_ctx.CustomerPhone);
        }

        return string.Empty;
    }

    [KernelFunction("set_contact_phone")]
    [Description("SAVE DELIVERY PHONE during checkout. Triggers: customer sends 10-digit mobile, or 'SAME' / 'this number' for WhatsApp number. Use when address saved but phone missing.")]
    public async Task<string> SetContactPhone(
        [Description("10-digit mobile number, or SAME")] string phoneOrSame)
    {
        _ctx.RecordTool("set_contact_phone");

        if (_ctx.Session.Cart.Count == 0)
        {
            return JsonSerializer.Serialize(new { success = false, message = "Cart is empty." });
        }

        var phone = DeliveryPhoneHelper.IsSameAsWhatsAppRequest(phoneOrSame)
            ? DeliveryPhoneHelper.NormalizeWhatsAppNumber(_ctx.CustomerPhone)
            : ResolveContactPhone(phoneOrSame);

        if (!DeliveryPhoneHelper.IsValid(phone))
        {
            _ctx.TextMessages.Add(CheckoutPrompts.BuildContactPhonePrompt(_ctx.CustomerPhone));
            return JsonSerializer.Serialize(new { success = false, message = "Invalid phone number." });
        }

        _ctx.Session.Delivery.ContactPhone = phone;
        _ctx.TextMessages.Add(
            $"Contact phone saved: {DeliveryPhoneHelper.FormatForDisplay(phone)}.");

        if (_delivery.IsAddressReadyForOrder(_ctx.Session.Delivery))
        {
            await ConfirmOrderAsync();
        }
        else
        {
            _ctx.TextMessages.Add("Say *checkout* to place your order.");
        }

        return JsonSerializer.Serialize(new
        {
            success = true,
            contactPhone = phone,
            suggestedNextStep = "confirm_order"
        });
    }

    [KernelFunction("select_payment_method")]
    [Description("FINALIZE ORDER with payment choice — creates real order. Triggers: 'COD', 'cash on delivery', 'pay online', 'UPI', 'card', 'razorpay', or button pay_cod / pay_online. Use when checkoutPhase is awaiting_payment_method.")]
    public async Task<string> SelectPaymentMethodAsync(
        [Description("cod for cash on delivery, razorpay for online/UPI/card")] string paymentMethod,
        CancellationToken cancellationToken = default)
    {
        _ctx.RecordTool("select_payment_method");

        if (_ctx.Session.Cart.Count == 0)
        {
            return JsonSerializer.Serialize(new { success = false, reason = "empty_cart", message = "Cart is empty." });
        }

        if (!_delivery.IsAddressReadyForOrder(_ctx.Session.Delivery))
        {
            return JsonSerializer.Serialize(new
            {
                success = false,
                reason = "missing_delivery_address",
                message = "Delivery address and contact phone must be saved before placing the order.",
                suggestedNextStep = "set_delivery_address_from_message"
            });
        }

        if (!_ctx.Session.AwaitingPaymentMethod)
        {
            return JsonSerializer.Serialize(new
            {
                success = false,
                reason = "not_awaiting_payment",
                message = "Call confirm_order first after delivery details are complete.",
                suggestedNextStep = "confirm_order"
            });
        }

        var normalized = PaymentMethodHelper.NormalizeChoice(paymentMethod);
        if (normalized is null)
        {
            _ctx.TextMessages.Add(CheckoutPrompts.BuildUnrecognizedPaymentMethodPrompt());
            return JsonSerializer.Serialize(new { success = false, reason = "unrecognized_payment_method" });
        }

        if (normalized == PaymentMethodHelper.Razorpay && !_payment.IsConfigured)
        {
            _ctx.TextMessages.Add(CheckoutPrompts.BuildOnlinePaymentUnavailablePrompt());
            return JsonSerializer.Serialize(new { success = false, reason = "online_payment_unavailable" });
        }

        try
        {
            var order = await _orders.CreateOrderFromCartAsync(
                _ctx.CustomerPhone,
                _ctx.Session.Cart,
                _ctx.Session.Delivery,
                normalized,
                _ctx.ConversationId,
                cancellationToken);

            _ctx.OrderId = order.Id;
            _ctx.Session.AwaitingPaymentMethod = false;
            _ctx.Session.Cart.Clear();
            _ctx.Session.LastSearchResults.Clear();
            _ctx.Session.Delivery = new DeliveryAddressState();

            var confirmationText = normalized == PaymentMethodHelper.Razorpay
                ? OrderSummaryFormatter.FormatWhatsAppPaymentPending(order)
                : OrderSummaryFormatter.FormatWhatsAppConfirmation(order);
            _ctx.TextMessages.Add(confirmationText);

            return JsonSerializer.Serialize(new
            {
                success = true,
                orderId = order.Id,
                paymentMethod = normalized,
                total = order.TotalAmount
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "select_payment_method failed for {Phone}", _ctx.CustomerPhone);
            return JsonSerializer.Serialize(new { success = false, reason = "order_failed", message = ex.Message });
        }
    }

    private bool TryGetSearchItem(int itemNumber, out SearchResultItemState item)
    {
        item = null!;
        return itemNumber > 0
            && _ctx.Session.LastSearchResults.FirstOrDefault(r => r.Index == itemNumber) is { } match
            && (item = match) is not null;
    }
}
