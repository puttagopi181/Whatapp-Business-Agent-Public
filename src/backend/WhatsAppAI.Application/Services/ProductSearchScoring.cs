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
            .Select(p => (Product: p, Score: ScoreTotalFit(p, query, terms)))
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Product.Price)
            .Select(x => x.Product)
            .ToList();
    }

    public static int ScoreTotalFit(Product product, string query, IReadOnlyList<string>? terms = null)
    {
        terms ??= ExtractMeaningfulTerms(query);
        return ScoreSemanticFit(product, terms) + ScoreRecipientOccasionBoost(product, query);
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

    public static int ScoreRecipientOccasionBoost(Product product, string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return 0;
        }

        var recipient = CustomerPreferenceHelper.DetectRecipient(query);
        var lowerQuery = query.ToLowerInvariant();
        var haystack = BuildSearchHaystack(product);
        var boost = 0;

        switch (recipient)
        {
            case CustomerPreferenceHelper.GiftRecipient.Father:
                boost += ScoreHaystackMatch(haystack, ["father", "dad", "daddy", "papa", "men", "man", "him"], 12);
                boost -= ScoreHaystackMatch(haystack, ["mother", "mom", "mum", "mummy", "women", "her", "wife"], 10);
                boost -= ScoreHaystackMatch(haystack, ["stem", "kids", "children", "toy", "baby"], 8);
                break;
            case CustomerPreferenceHelper.GiftRecipient.Mother:
                boost += ScoreHaystackMatch(haystack, ["mother", "mom", "mum", "mummy", "women", "her", "woman"], 12);
                boost -= ScoreHaystackMatch(haystack, ["father", "dad", "daddy", "men", "him", "husband"], 10);
                break;
            case CustomerPreferenceHelper.GiftRecipient.Wife:
                boost += ScoreHaystackMatch(haystack, ["wife", "women", "her", "romantic", "love", "anniversary"], 10);
                boost -= ScoreHaystackMatch(haystack, ["father", "dad", "mother", "kids", "stem"], 8);
                break;
            case CustomerPreferenceHelper.GiftRecipient.Husband:
                boost += ScoreHaystackMatch(haystack, ["husband", "men", "him", "man", "romantic"], 10);
                boost -= ScoreHaystackMatch(haystack, ["wife", "mother", "women", "kids"], 8);
                break;
        }

        if (lowerQuery.Contains("father") && lowerQuery.Contains("day"))
        {
            boost += ScoreHaystackMatch(haystack, ["father", "dad", "fathers day", "father's day"], 15);
            boost -= ScoreHaystackMatch(haystack, ["mother", "mothers day", "mother's day", "birthday"], 12);
        }

        if (lowerQuery.Contains("mother") && lowerQuery.Contains("day"))
        {
            boost += ScoreHaystackMatch(haystack, ["mother", "mom", "mothers day", "mother's day"], 15);
            boost -= ScoreHaystackMatch(haystack, ["father", "fathers day", "father's day"], 12);
        }

        if (!lowerQuery.Contains("birthday") && !lowerQuery.Contains("bday"))
        {
            boost -= ScoreHaystackMatch(haystack, ["birthday", "bday", "birth day"], 6);
        }

        return boost;
    }

    public static bool MatchesKeywordQuery(Product product, string query)
    {
        var terms = ExtractMeaningfulTerms(query);
        if (terms.Count == 0)
        {
            return false;
        }

        return ScoreTotalFit(product, query, terms) >= Math.Max(3, terms.Count * 2);
    }

    public static List<string> ExtractMeaningfulTerms(string query) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(term => term.Length > 1 && !StopWords.Contains(term))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static bool ContainsTerm(string haystack, string term) =>
        !string.IsNullOrWhiteSpace(haystack)
        && haystack.Contains(term, StringComparison.OrdinalIgnoreCase);

    private static string BuildSearchHaystack(Product product) =>
        $"{product.Name} {product.Description} {product.AiSummary} {string.Join(' ', product.Tags)} {product.Category}"
            .ToLowerInvariant();

    private static int ScoreHaystackMatch(string haystack, IReadOnlyList<string> needles, int weight)
    {
        foreach (var needle in needles)
        {
            if (haystack.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                return weight;
            }
        }

        return 0;
    }

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "for", "my", "your", "me", "i", "we", "is", "are", "to", "of", "in", "on", "at", "with",
        "and", "or", "what", "can", "you", "get", "have", "has", "do", "does", "please", "show", "some", "any",
        "looking", "want", "need", "find", "give", "something", "all", "our", "us", "be", "it", "this", "that"
    };
}
