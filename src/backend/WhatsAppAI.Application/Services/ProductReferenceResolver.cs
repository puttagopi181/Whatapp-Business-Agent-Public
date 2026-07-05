using WhatsAppAI.Domain.Interfaces;

namespace WhatsAppAI.Application.Services;

/// <summary>
/// Resolves explicit product picks from AI-provided item numbers or product names.
/// </summary>
public static class ProductReferenceResolver
{
    public static bool TryResolve(
        string? reference,
        IReadOnlyList<SearchResultItemState> results,
        out SearchResultItemState selected)
    {
        selected = null!;

        if (results.Count == 0 || string.IsNullOrWhiteSpace(reference))
        {
            return false;
        }

        var text = reference.Trim();

        if (int.TryParse(text, out var index) && TryByIndex(results, index, out selected))
        {
            return true;
        }

        var digits = ExtractListIndexDigits(text);
        if (int.TryParse(digits, out index) && TryByIndex(results, index, out selected))
        {
            return true;
        }

        var nameMatch = FindBestNameMatch(text, results);
        if (nameMatch is not null)
        {
            selected = nameMatch;
            return true;
        }

        return false;
    }

    private static SearchResultItemState? FindBestNameMatch(
        string text,
        IReadOnlyList<SearchResultItemState> results)
    {
        var lower = text.ToLowerInvariant();
        SearchResultItemState? best = null;
        var bestScore = 0;

        foreach (var item in results)
        {
            var name = item.Name.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var nameLower = name.ToLowerInvariant();
            if (string.Equals(lower, nameLower, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }

            if (lower.Contains(nameLower, StringComparison.OrdinalIgnoreCase))
            {
                var score = nameLower.Length + 200;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = item;
                }
            }

            if (nameLower.Contains(lower, StringComparison.OrdinalIgnoreCase) && lower.Length >= 4)
            {
                var score = lower.Length + 150;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = item;
                }
            }

            var tokenScore = ScoreTokenOverlap(text, name);
            if (tokenScore > bestScore)
            {
                bestScore = tokenScore;
                best = item;
            }
        }

        return best;
    }

    public static bool TryResolveFromCart(
        string? reference,
        IReadOnlyList<CartItemState> cart,
        out CartItemState selected)
    {
        selected = null!;

        if (cart.Count == 0 || string.IsNullOrWhiteSpace(reference))
        {
            return false;
        }

        var text = reference.Trim();
        CartItemState? best = null;
        var bestScore = 0;

        foreach (var item in cart)
        {
            var name = item.Name.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var nameLower = name.ToLowerInvariant();
            var lower = text.ToLowerInvariant();

            if (string.Equals(lower, nameLower, StringComparison.OrdinalIgnoreCase)
                || lower.Contains(nameLower, StringComparison.OrdinalIgnoreCase)
                || nameLower.Contains(lower, StringComparison.OrdinalIgnoreCase))
            {
                selected = item;
                return true;
            }

            var tokenScore = ScoreTokenOverlap(text, name);
            if (tokenScore > bestScore)
            {
                bestScore = tokenScore;
                best = item;
            }
        }

        if (best is not null && bestScore > 0)
        {
            selected = best;
            return true;
        }

        return false;
    }

    private static int ScoreTokenOverlap(string reference, string productName)
    {
        var refTokens = ExtractProductTokens(reference);
        if (refTokens.Count == 0)
        {
            return 0;
        }

        var nameLower = productName.ToLowerInvariant();
        var matched = refTokens.Count(token => nameLower.Contains(token, StringComparison.OrdinalIgnoreCase));
        if (matched == 0)
        {
            return 0;
        }

        if (matched >= 2 || (matched == 1 && refTokens[0].Length >= 5))
        {
            return matched * 80 + refTokens
                .Where(t => nameLower.Contains(t, StringComparison.OrdinalIgnoreCase))
                .Sum(t => t.Length);
        }

        return 0;
    }

    private static List<string> ExtractProductTokens(string text) =>
        text.Split([' ', ',', '-', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t.Length > 2 && !ProductTokenStopWords.Contains(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static readonly HashSet<string> ProductTokenStopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "you", "your", "show", "see", "can", "any", "have", "with", "this", "that",
        "from", "about", "please", "share", "chat", "them", "they", "where", "are", "our", "some"
    };

    private static string ExtractListIndexDigits(string text)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            text,
            @"(?:^|\s)#?(\d{1,2})(?:\s|$|\.|,)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        if (match.Success)
        {
            return match.Groups[1].Value;
        }

        if (text.Trim().All(c => char.IsDigit(c) || char.IsWhiteSpace(c)))
        {
            return new string(text.Where(char.IsDigit).ToArray());
        }

        return string.Empty;
    }

    private static bool TryByIndex(
        IReadOnlyList<SearchResultItemState> results,
        int index,
        out SearchResultItemState selected)
    {
        selected = results.FirstOrDefault(r => r.Index == index)!;
        return selected is not null;
    }
}
