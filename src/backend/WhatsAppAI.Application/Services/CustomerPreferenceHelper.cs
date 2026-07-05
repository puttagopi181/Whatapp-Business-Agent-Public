using System.Text;
using System.Text.RegularExpressions;

namespace WhatsAppAI.Application.Services;

/// <summary>
/// Uses the recipient the customer actually named — never swaps gender or relationship.
/// </summary>
public static class CustomerPreferenceHelper
{
    private static readonly Regex FatherPattern = new(
        @"\b(father'?s? day|fathers day|father|dad|daddy|papa)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex MotherPattern = new(
        @"\b(mother'?s? day|mothers day|mother|mom|mum|mummy|mama)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex WifePattern = new(
        @"\b(wife|for her|my woman|girlfriend)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex HusbandPattern = new(
        @"\b(husband|for him|my man|boyfriend)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ForMyRecipientPattern = new(
        @"(?:gift\s+)?(?:to|for)\s+(my\s+(?:father|dad|daddy|papa|mother|mom|mum|mummy|wife|husband|girlfriend|boyfriend|partner))\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex MyRecipientPattern = new(
        @"\bmy\s+(father|dad|daddy|papa|mother|mom|mum|mummy|wife|husband|girlfriend|boyfriend|partner)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public enum GiftRecipient
    {
        None,
        Father,
        Mother,
        Husband,
        Wife
    }

    /// <summary>
    /// Exact recipient phrase in bot voice, mirroring what the customer said (e.g. "my father" → "your father").
    /// </summary>
    public static string? TryExtractRecipientLabel(string latestMessage)
    {
        if (string.IsNullOrWhiteSpace(latestMessage))
        {
            return null;
        }

        var forMy = ForMyRecipientPattern.Match(latestMessage);
        if (forMy.Success)
        {
            return MyToYour(forMy.Groups[1].Value);
        }

        var my = MyRecipientPattern.Match(latestMessage);
        if (my.Success)
        {
            return MyToYour(my.Value);
        }

        return DetectRecipient(latestMessage) switch
        {
            GiftRecipient.Father => "your father",
            GiftRecipient.Mother => "your mother",
            GiftRecipient.Wife => "your wife",
            GiftRecipient.Husband => "your husband",
            _ => null
        };
    }

    public static bool HasExplicitRecipient(string latestMessage) =>
        TryExtractRecipientLabel(latestMessage) is not null;

    public static string? TryBuildSearchIntro(int productCount, string latestMessage)
    {
        var label = TryExtractRecipientLabel(latestMessage);
        if (label is null)
        {
            return null;
        }

        return $"Here are {productCount} gift ideas for {label}. Reply with a number or product name to add to cart.";
    }

    public static string? TryBuildSelectionPrompt(int productCount, bool hasItemsInCart, string latestMessage)
    {
        var label = TryExtractRecipientLabel(latestMessage);
        if (label is null)
        {
            return null;
        }

        if (productCount == 1)
        {
            return $"Say *add to cart* if you'd like this for {label}.";
        }

        return hasItemsInCart
            ? $"Which one would you like for {label}? Say *add to cart*, the product name, or *checkout* when ready."
            : $"Which one would you like for {label}? Say *add to cart* or name the product.";
    }

    public static GiftRecipient DetectRecipient(string latestMessage)
    {
        if (string.IsNullOrWhiteSpace(latestMessage))
        {
            return GiftRecipient.None;
        }

        var text = latestMessage.Trim();

        if (FatherPattern.IsMatch(text))
        {
            return GiftRecipient.Father;
        }

        if (MotherPattern.IsMatch(text))
        {
            return GiftRecipient.Mother;
        }

        if (WifePattern.IsMatch(text))
        {
            return GiftRecipient.Wife;
        }

        if (HusbandPattern.IsMatch(text))
        {
            return GiftRecipient.Husband;
        }

        return GiftRecipient.None;
    }

    public static string BuildPreferenceBlock(string latestMessage, string conversationContext)
    {
        var label = TryExtractRecipientLabel(latestMessage);
        var latest = latestMessage.ToLowerInvariant();
        var sb = new StringBuilder("Customer preferences (MUST follow — override any conflicting catalog text):");

        if (label is not null)
        {
            sb.AppendLine($"\n- Recipient: {label}. Use this EXACT phrase when referring to who the gift is for.");
            sb.AppendLine("- Do NOT mention any other person, gender, or relationship (no mother if they said father, etc.).");
        }

        if (latest.Contains("romantic") || latest.Contains("anniversary") || latest.Contains("valentine"))
        {
            sb.AppendLine("- Occasion: romantic / love. Keep tone intimate and thoughtful.");
        }

        if (latest.Contains("birthday") || latest.Contains("bday"))
        {
            sb.AppendLine("- Occasion: birthday celebration.");
        }

        if (FatherPattern.IsMatch(latest) && latest.Contains("day"))
        {
            sb.AppendLine("- Occasion: Father's Day.");
        }

        if (MotherPattern.IsMatch(latest) && latest.Contains("day"))
        {
            sb.AppendLine("- Occasion: Mother's Day.");
        }

        if (sb.Length <= 80)
        {
            sb.AppendLine("\n- Match the customer's latest message for recipient and occasion.");
        }

        return sb.ToString();
    }

    public static string SanitizeGeneratedText(string text, string latestMessage, string? conversationContext = null)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return text;
        }

        var body = text.Trim();
        var recipient = DetectRecipient(latestMessage);

        switch (recipient)
        {
            case GiftRecipient.Father:
                body = RemovePhrases(body,
                    "mother", "mom", "mum", "mummy", "mother's day", "mothers day", "for her", "your wife", "for your wife");
                body = ReplacePhrase(body, "for your mother", "for your father");
                body = ReplacePhrase(body, "for her", "for him");
                break;
            case GiftRecipient.Mother:
                body = RemovePhrases(body,
                    "father", "dad", "daddy", "father's day", "fathers day", "for him", "your husband", "for your husband");
                body = ReplacePhrase(body, "for your father", "for your mother");
                body = ReplacePhrase(body, "for him", "for her");
                break;
            case GiftRecipient.Wife:
                body = RemovePhrases(body,
                    "husband", "father's day", "fathers day", "dad", "for him", "mother's day", "mothers day");
                body = ReplacePhrase(body, " or wife", string.Empty);
                break;
            case GiftRecipient.Husband:
                body = RemovePhrases(body,
                    "wife", "mother's day", "mothers day", "mom", "for her");
                break;
        }

        var latest = latestMessage.ToLowerInvariant();
        if (!latest.Contains("birthday") && !latest.Contains("bday"))
        {
            body = RemovePhrases(body, "birthday", "birth day", "b-day", "special day");
        }

        if (!latest.Contains("anniversary"))
        {
            body = RemovePhrases(body, "anniversary");
        }

        return Regex.Replace(body, @"\s{2,}", " ").Trim(' ', ',', '.', '-');
    }

    /// <summary>
    /// Drops catalog tags that conflict with the customer's stated recipient or occasion.
    /// </summary>
    public static IReadOnlyList<string> FilterCatalogTags(IReadOnlyList<string> tags, string latestMessage)
    {
        if (tags.Count == 0 || string.IsNullOrWhiteSpace(latestMessage))
        {
            return tags;
        }

        var latest = latestMessage.ToLowerInvariant();
        var recipient = DetectRecipient(latestMessage);
        var filtered = new List<string>();

        foreach (var tag in tags)
        {
            var parts = tag.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                parts = [tag];
            }

            foreach (var part in parts)
            {
                var t = part.ToLowerInvariant();

                if (recipient == GiftRecipient.Father
                    && (t.Contains("mother") || t.Contains("mom") || t.Contains("mum") || t.Contains("wife") || t.Contains("birthday")))
                {
                    continue;
                }

                if (recipient == GiftRecipient.Mother
                    && (t.Contains("father") || t.Contains("dad") || t.Contains("husband")))
                {
                    continue;
                }

                if (!latest.Contains("birthday") && !latest.Contains("bday")
                    && (t.Contains("birthday") || t.Contains("bday")))
                {
                    continue;
                }

                if (!latest.Contains("anniversary") && t.Contains("anniversary"))
                {
                    continue;
                }

                filtered.Add(part.Trim());
            }
        }

        return filtered.Count > 0 ? filtered : tags.Take(2).ToList();
    }

    private static string MyToYour(string phrase) =>
        Regex.Replace(phrase.Trim(), @"^my\s+", "your ", RegexOptions.IgnoreCase);

    private static string ReplacePhrase(string text, string from, string to) =>
        Regex.Replace(text, Regex.Escape(from), to, RegexOptions.IgnoreCase);

    private static string RemovePhrases(string text, params string[] phrases)
    {
        foreach (var phrase in phrases)
        {
            text = Regex.Replace(text, Regex.Escape(phrase), string.Empty, RegexOptions.IgnoreCase);
        }

        return text;
    }
}
