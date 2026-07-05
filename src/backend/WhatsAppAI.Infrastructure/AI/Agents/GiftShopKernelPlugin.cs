using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using WhatsAppAI.Application.Interfaces;
using WhatsAppAI.Application.Services;
using WhatsAppAI.Domain.Entities;
using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Infrastructure.AI.Agents;

/// <summary>
/// Semantic Kernel plugin — each function reads/writes real catalog and session state.
/// </summary>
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
    [Description("Read-only snapshot of this chat session: cart contents, delivery address progress, last products shown, and checkout readiness. Call FIRST when the customer message is ambiguous or you need to know what they are referring to.")]
    public string GetSessionContext()
    {
        _ctx.RecordTool("get_session_context");
        var delivery = _ctx.Session.Delivery;
        var cartTotal = _ctx.Session.Cart.Sum(i => i.UnitPrice * i.Quantity);

        return JsonSerializer.Serialize(new
        {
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

    [KernelFunction("get_shop_overview")]
    [Description("Scan the full in-stock catalog and return categories, counts, price ranges, and sample products. REQUIRED on a customer's first message — use this to welcome them and summarize what the shop offers before searching.")]
    public async Task<string> GetShopOverviewAsync()
    {
        _ctx.RecordTool("get_shop_overview");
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
    [Description("List ALL active in-stock products with names, prices, and photos. Use when customer asks for full catalog, all products, what you sell, or 'what products do you have'.")]
    public async Task<string> ListAllProductsAsync(
        [Description("Max products to return (default 30)")] int limit = 30)
    {
        _ctx.RecordTool("list_all_products");
        var products = await _search.ListActiveProductsAsync(limit);
        return await BindProductsAndReturnJsonAsync(products, "list");
    }

    [KernelFunction("search_products")]
    [Description("Search gifts by what the customer describes (occasion, recipient, style, budget). Matches admin description and AI summary — category is optional, not required.")]
    public async Task<string> SearchProductsAsync(
        [Description("What the customer is looking for, or category name")] string query,
        [Description("Maximum price in INR, optional")] decimal? maxPrice = null,
        [Description("Category filter, optional")] string? category = null,
        [Description("Max results (default 5)")] int limit = 5)
    {
        _ctx.RecordTool("search_products");
        var effectiveQuery = ResolveCustomerQuery(query);
        var (products, method) = await _search.SearchByCriteriaAsync(effectiveQuery, maxPrice, category, limit);
        _logger.LogInformation("SK search_products returned {Count} via {Method}", products.Count, method);
        return await BindProductsAndReturnJsonAsync(products, method, effectiveQuery);
    }

    [KernelFunction("filter_by_budget")]
    [Description("Find gifts matching a description within a maximum budget in INR.")]
    public async Task<string> FilterByBudgetAsync(
        [Description("What the customer wants, e.g. birthday gift")] string query,
        [Description("Maximum price in INR")] decimal maxPrice,
        [Description("Max results (default 5)")] int limit = 5)
    {
        _ctx.RecordTool("filter_by_budget");
        var effectiveQuery = ResolveCustomerQuery(query);
        var (products, method) = await _search.SearchByCriteriaAsync(effectiveQuery, maxPrice, null, limit);
        return await BindProductsAndReturnJsonAsync(products, method, $"{effectiveQuery} under ₹{maxPrice:0}");
    }

    [KernelFunction("filter_by_occasion")]
    [Description("Browse gifts for a specific occasion such as birthday, anniversary, wedding, or Father's Day.")]
    public async Task<string> FilterByOccasionAsync(
        [Description("Occasion name")] string occasion,
        [Description("Maximum price in INR, optional")] decimal? maxPrice = null,
        [Description("Max results (default 5)")] int limit = 8)
    {
        _ctx.RecordTool("filter_by_occasion");
        var effectiveQuery = ResolveCustomerQuery(occasion);
        var (products, method) = await _search.SearchByCriteriaAsync(effectiveQuery, maxPrice, null, limit);
        return await BindProductsAndReturnJsonAsync(products, method, _ctx.UserMessage.Length > effectiveQuery.Length ? _ctx.UserMessage : effectiveQuery);
    }

    [KernelFunction("get_similar_products")]
    [Description("Find products similar to an item number from the last search or catalog list.")]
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
    [Description("Compare two products by item number from the last results — price, discount, stock, description.")]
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
    [Description("Get full details for a product by item number from the last search/list results — price, discount, stock, description.")]
    public string GetProductDetails(
        [Description("Item number from last results (1, 2, 3...)")] int itemNumber)
    {
        _ctx.RecordTool("get_product_details");
        if (!TryGetSearchItem(itemNumber, out var item))
        {
            return JsonSerializer.Serialize(new { success = false, message = "No product at that number. List or search products first." });
        }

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
    [Description("Remove an item from the cart by its line number (1 = first item in cart).")]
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
    [Description("Change quantity for a cart line item.")]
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
    [Description("Get the customer's recent order history and status.")]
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
    [Description("List all product categories in the shop.")]
    public async Task<string> ListCategoriesAsync()
    {
        _ctx.RecordTool("list_categories");
        var categories = await _categories.GetAllAsync();
        var payload = categories.Select(c => new { c.Id, c.Name, c.Description }).ToList();
        return JsonSerializer.Serialize(new { count = payload.Count, categories = payload });
    }

    [KernelFunction("view_cart")]
    [Description("Show the customer their cart when they ask what's in it, cart total, or to review before checkout. Sends a friendly summary automatically.")]
    public async Task<string> ViewCartAsync()
    {
        _ctx.RecordTool("view_cart");
        var summary = ProductResponseFormatter.FormatCartSummary(_ctx.Session);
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
    [Description("Add a product to cart from the last search/list. Pass itemNumber from the shortlist (required when multiple items shown). Use productReference from AI pre-classification when available.")]
    public async Task<string> AddToCart(
        [Description("Item number from last results")] int itemNumber = 0)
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

    private string ResolveCustomerQuery(string toolQuery) =>
        string.IsNullOrWhiteSpace(toolQuery) ? _ctx.UserMessage : toolQuery.Trim();

    [KernelFunction("set_delivery_slot")]
    [Description("Set preferred delivery date and time slot before confirming order.")]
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
    [Description("Save gift message or engraving text for a cart item or product number.")]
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
    [Description("Cancel a recently placed order by order ID prefix (first 8 chars).")]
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
    [Description("Add items from a past order back to the cart.")]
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
    [Description("Check if we deliver to a 6-digit pincode. Call when customer shares or asks about their area.")]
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
    [Description("List pincodes and areas we deliver to.")]
    public string ListServiceAreas()
    {
        _ctx.RecordTool("list_service_areas");
        return JsonSerializer.Serialize(new
        {
            serviceArea = _delivery.ServiceAreaLabel,
            servedPincodes = _delivery.GetServedPincodes()
        });
    }

    [KernelFunction("set_delivery_address_from_message")]
    [Description("Parse and save delivery address from the customer's free-form WhatsApp message during checkout. Use when cart has items, shop already asked for delivery details, and customer sends recipient name + street + city + 6-digit pincode in one message. NEVER call search_products for address messages.")]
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
    [Description("Save delivery address with structured fields before placing order. Prefer set_delivery_address_from_message when customer sends address as one natural WhatsApp message. Pincode must be in our service area.")]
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
    [Description("Get the delivery address saved for this order.")]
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
    [Description("Place the order from the current cart. Requires delivery address saved via set_delivery_address or set_delivery_address_from_message. Creates a real order in the shop system. Call when customer says checkout and address is complete.")]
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
    [Description("Empty the shopping cart when the customer asks to clear or remove cart items only — NOT a full conversation reset.")]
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
    [Description("Full fresh start — main menu, start over, reset conversation, begin again. Clears cart, delivery, and browsing context. Use when customer wants to restart completely (NOT the same as clear_cart).")]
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
    [Description("Send product photo/video for an item number from last search results.")]
    public string ShowProductPhoto(
        [Description("Item number (default 1)")] int itemNumber = 1)
    {
        _ctx.RecordTool("show_product_photo");
        if (!TryGetSearchItem(itemNumber, out var item))
        {
            return JsonSerializer.Serialize(new { success = false, message = "No product found for that number." });
        }

        var caption = ProductResponseFormatter.FormatSearchResultCaption(item);
        ProductMediaHelper.QueueSearchResultMedia(item, caption, _ctx.Images, _ctx.Videos, _ctx.TextMessages);

        var hasImage = !string.IsNullOrWhiteSpace(item.ImageUrl);
        var hasVideo = !string.IsNullOrWhiteSpace(item.VideoUrl);
        return JsonSerializer.Serialize(new
        {
            success = true,
            sent = hasImage && hasVideo ? "image_and_video" : hasImage ? "image" : hasVideo ? "video" : "text_only",
            item = item.Name
        });
    }

    [KernelFunction("show_all_last_results_media")]
    [Description(
        "Send photos/videos for EVERY item from the customer's LAST search or shortlist (the numbered list just shown). " +
        "Use ONLY when they explicitly ask to see all those items with images/videos — e.g. 'show all with photos', 'show pictures for all 5', 'see all of them with images'. " +
        "Do NOT use for the full shop catalog — use list_all_products for that.")]
    public async Task<string> ShowAllLastResultsMediaAsync()
    {
        _ctx.RecordTool("show_all_last_results_media");
        return JsonSerializer.Serialize(await QueueAllLastSearchResultsMediaAsync());
    }

    private async Task<object> QueueAllLastSearchResultsMediaAsync()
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
            $"Here are all {results.Count} items from your last list — photos or videos where we have them, details for the rest:");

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

        if (method == "list")
        {
            _ctx.TextMessages.Add(ProductResponseFormatter.FormatCatalogIntro(products.Count));
        }
        else if (!string.IsNullOrWhiteSpace(customerQuery))
        {
            var intro = await _rag.GenerateSearchIntroAsync(customerQuery, products, _ctx.ConversationContext);
            _ctx.TextMessages.Add(intro);
        }
        else
        {
            _ctx.TextMessages.Add(ProductResponseFormatter.FormatSearchIntro(products.Count));
        }

        if (products.Count > 3)
        {
            foreach (var chunk in ProductResponseFormatter.SplitForWhatsApp(
                         ProductResponseFormatter.FormatCompactProductIndex(products)))
            {
                _ctx.TextMessages.Add(chunk);
            }

            await QueueProductMediaAsync(
                includeAllMedia ? products : products.Take(3).ToList(),
                customerQuery,
                includeAllMedia,
                skipAvailabilityNotes: includeAllMedia);
        }
        else if (method == "list")
        {
            _ctx.TextMessages.Add(ProductResponseFormatter.FormatProductListText(products));
            await QueueProductMediaAsync(products, customerQuery, includeAllMedia: false);
        }
        else
        {
            await QueueProductMediaAsync(products, customerQuery, includeAllMedia, skipAvailabilityNotes: includeAllMedia);
        }

        if (products.Count >= 1)
        {
            var selectionPrompt = await _rag.GenerateProductSelectionPromptAsync(
                _ctx.UserMessage,
                products.Count,
                _ctx.Session.Cart.Count > 0,
                _ctx.ConversationContext);
            _ctx.TextMessages.Add(selectionPrompt);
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

        for (var i = 0; i < displayCount; i++)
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
    [Description("Save delivery contact phone during checkout. Use when address is saved but phone is missing. Pass SAME for this WhatsApp number or a 10-digit mobile.")]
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
    [Description("Place the order after the customer chooses payment. Use when awaitingPaymentMethod is true. Pass cod for cash on delivery or razorpay for online pay (UPI/card).")]
    public async Task<string> SelectPaymentMethodAsync(
        [Description("Payment choice: cod or razorpay")] string paymentMethod,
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
