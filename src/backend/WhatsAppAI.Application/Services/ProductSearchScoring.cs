using WhatsAppAI.Domain.Entities;

namespace WhatsAppAI.Application.Services;

/// <summary>
/// Ranks products by admin description, AI summary, tags, and name — category is supplementary only.
/// </summary>
public static class ProductSearchScoring
{
    public static bool ShouldApplyCategoryFilter(string query, string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return false;
        }

        return query.Contains(category.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static List<Product> ReRankByQueryFit(IReadOnlyList<Product> products, string query)
    {
        var terms = ExtractMeaningfulTerms(query);
        if (terms.Count == 0)
        {
            return products.ToList();
        }

        return products
            .Select(p => (Product: p, Score: ScoreSemanticFit(p, terms)))
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Product.Price)
            .Select(x => x.Product)
            .ToList();
    }

    public static int ScoreSemanticFit(Product product, IReadOnlyList<string> queryTerms)
    {
        var description = $"{product.Description} {product.AiSummary ?? string.Empty}".Trim();
        var name = product.Name;
        var tags = string.Join(' ', product.Tags);
        var category = product.Category;
        var score = 0;

        foreach (var term in queryTerms)
        {
            if (ContainsTerm(description, term))
            {
                score += 5;
            }

            if (product.Tags.Any(t => t.Contains(term, StringComparison.OrdinalIgnoreCase)))
            {
                score += 4;
            }

            if (ContainsTerm(name, term))
            {
                score += 3;
            }

            if (ContainsTerm(tags, term))
            {
                score += 2;
            }

            if (ContainsTerm(category, term))
            {
                score += 1;
            }
        }

        return score;
    }

    public static bool MatchesKeywordQuery(Product product, string query)
    {
        var terms = ExtractMeaningfulTerms(query);
        if (terms.Count == 0)
        {
            return false;
        }

        return ScoreSemanticFit(product, terms) >= Math.Max(3, terms.Count * 2);
    }

    public static List<string> ExtractMeaningfulTerms(string query) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(term => term.Length > 1 && !StopWords.Contains(term))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static bool ContainsTerm(string haystack, string term) =>
        !string.IsNullOrWhiteSpace(haystack)
        && haystack.Contains(term, StringComparison.OrdinalIgnoreCase);

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "for", "my", "your", "me", "i", "we", "is", "are", "to", "of", "in", "on", "at", "with",
        "and", "or", "what", "can", "you", "get", "have", "has", "do", "does", "please", "show", "some", "any",
        "looking", "want", "need", "find", "give", "something", "all", "our", "us", "be", "it", "this", "that"
    };
}
