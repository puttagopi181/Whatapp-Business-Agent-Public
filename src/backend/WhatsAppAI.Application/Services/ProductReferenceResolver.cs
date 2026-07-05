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
        }

        return best;
    }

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
