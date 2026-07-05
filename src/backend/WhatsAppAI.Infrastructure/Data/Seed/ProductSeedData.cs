using WhatsAppAI.Domain.Entities;

namespace WhatsAppAI.Infrastructure.Data.Seed;

public static class ProductSeedData
{
    public static IReadOnlyList<Product> GetProducts(Guid tenantId, DateTime seedTime)
    {
        return
        [
            Create(tenantId, seedTime, "Romantic Rose Candle Set", "Hand-poured rose-scented candles in a gift box, perfect for date nights.", "Romantic", ["candle", "rose", "anniversary"], 799, 25, "https://images.unsplash.com/photo-1602602433966-9699388492bf?w=600"),
            Create(tenantId, seedTime, "Personalized Photo Frame", "Wooden frame with custom engraving for your favorite memory.", "Personalized", ["photo", "custom", "gift"], 1299, 20, "https://images.unsplash.com/photo-1513519245088-0e12902e5a38?w=600"),
            Create(tenantId, seedTime, "Luxury Chocolate Hamper", "Assorted artisan chocolates in a premium wicker basket.", "Food & Treats", ["chocolate", "hamper", "sweet"], 1499, 30, "https://images.unsplash.com/photo-1549007953-2f2dc0b24019?w=600"),
            Create(tenantId, seedTime, "Anniversary Mug Set", "Pair of ceramic mugs with heart design for couples.", "Romantic", ["mug", "couple", "anniversary"], 449, 40, "https://images.unsplash.com/photo-1514228742587-6b1558fcca73?w=600"),
            Create(tenantId, seedTime, "Scented Diffuser Gift Box", "Lavender reed diffuser with essential oils for a calming home.", "Home & Wellness", ["diffuser", "lavender", "relaxation"], 899, 35, "https://images.unsplash.com/photo-1608571423902-eed4a5ad8108?w=600"),
            Create(tenantId, seedTime, "Birthday Balloon Bouquet", "Colorful helium balloon arrangement with birthday banner.", "Birthday", ["balloon", "party", "celebration"], 599, 15, "https://images.unsplash.com/photo-1530103862673-de027c74351b?w=600"),
            Create(tenantId, seedTime, "Succulent Garden Kit", "Mini succulent plants in decorative pots for desk or shelf.", "Plants", ["succulent", "green", "desk"], 699, 28, "https://images.unsplash.com/photo-1459411552885-8410359b20ec?w=600"),
            Create(tenantId, seedTime, "Silver Friendship Bracelet", "Adjustable silver bracelet with charm, ideal for best friends.", "Jewelry", ["bracelet", "friendship", "silver"], 549, 50, "https://images.unsplash.com/photo-1611591436357-9a5165615320?w=600"),
            Create(tenantId, seedTime, "Gourmet Coffee Gift Set", "Premium ground coffee with mug and French press mini kit.", "Food & Treats", ["coffee", "gourmet", "morning"], 1199, 22, "https://images.unsplash.com/photo-1495474472287-4d71bcdd2089?w=600"),
            Create(tenantId, seedTime, "Spa Relaxation Hamper", "Bath salts, body lotion, and scented candles for self-care.", "Home & Wellness", ["spa", "relax", "self-care"], 1699, 18, "https://images.unsplash.com/photo-1540555700478-4be289fbecef?w=600"),
            Create(tenantId, seedTime, "Kids Superhero Gift Pack", "Cap, mask, and activity book for young superhero fans.", "Kids", ["superhero", "kids", "fun"], 499, 45, "https://images.unsplash.com/photo-1515488042361-ee00e3ddd4e4?w=600"),
            Create(tenantId, seedTime, "Handmade Greeting Card Set", "Set of 10 artisan cards for birthdays, thanks, and celebrations.", "Stationery", ["cards", "handmade", "greeting"], 349, 60, "https://images.unsplash.com/photo-1513885535751-04e5884b7cc0?w=600"),
            Create(tenantId, seedTime, "Crystal Desk Paperweight", "Decorative crystal paperweight for office or study desk.", "Office", ["crystal", "desk", "decor"], 999, 12, "https://images.unsplash.com/photo-1610701596007-1150272a4cce?w=600"),
            Create(tenantId, seedTime, "Wedding Keepsake Box", "Elegant velvet box for rings and small wedding mementos.", "Wedding", ["wedding", "keepsake", "luxury"], 1899, 10, "https://images.unsplash.com/photo-1519741497674-611481863552?w=600"),
            Create(tenantId, seedTime, "Tea Lovers Sampler", "Assorted herbal and black teas with infuser and honey dipper.", "Food & Treats", ["tea", "sampler", "wellness"], 849, 32, "https://images.unsplash.com/photo-1556679343-c7306c1976bc?w=600"),
            Create(tenantId, seedTime, "LED Fairy Light Jar", "Mason jar filled with warm fairy lights for cozy decor.", "Home & Wellness", ["lights", "decor", "cozy"], 399, 55, "https://images.unsplash.com/photo-1513506003901-1e6a229e2d15?w=600"),
            Create(tenantId, seedTime, "Graduation Success Plaque", "Engraved wooden plaque celebrating academic achievement.", "Occasions", ["graduation", "success", "personalized"], 749, 20, "https://images.unsplash.com/photo-1523050854058-8df90110c9f1?w=600"),
            Create(tenantId, seedTime, "Pet Lover Gift Basket", "Treats, toy, and bandana for dogs and cats.", "Pets", ["pet", "dog", "cat"], 649, 25, "https://images.unsplash.com/photo-1450778869180-41d060edd600?w=600")
        ];
    }

    private static Product Create(
        Guid tenantId,
        DateTime seedTime,
        string name,
        string description,
        string category,
        string[] tags,
        decimal price,
        int stock,
        string imageUrl)
    {
        return new Product
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = name,
            Description = description,
            Category = category,
            Tags = tags.ToList(),
            Price = price,
            StockQuantity = stock,
            ImageUrl = imageUrl,
            IsActive = true,
            CreatedAt = seedTime,
            UpdatedAt = seedTime,
            IsDeleted = false
        };
    }
}
