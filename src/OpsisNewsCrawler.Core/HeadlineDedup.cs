using System.Net;
using System.Text.RegularExpressions;

namespace OpsisNewsCrawler.Core;

/// <summary>
/// Finds the same story told by different publishers: titles that are not equal but share almost all their words
/// ("Eurogroup: no change in the fiscal path" / "No change in the fiscal path, says Eurogroup").
/// </summary>
public static class HeadlineDedup
{
    private const int MinWordLength = 3;
    private const int MinWords = 4;
    private const double Threshold = 0.7;
    private const string NumberPrefix = "#number:";

    /// <summary>The set of significant lower-case words of a title (accents removed, punctuation ignored).</summary>
    public static HashSet<string> Words(string? title)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(title)) return set;
        var text = StripAccents(WebUtility.HtmlDecode(title)).ToLowerInvariant().Replace('ς', 'σ');
        // Keep exact numeric evidence (including short numbers, decimal/grouping
        // separators, signs and percentages) separately from lexical similarity.
        foreach (Match m in Regex.Matches(text, @"(?<![\p{L}\p{N}])[-+−]?\p{Nd}+(?:[.,]\p{Nd}+)*(?:\s*%)?(?![\p{L}\p{N}])"))
            set.Add(NumberPrefix + m.Value.Replace(" ", "").Replace('−', '-'));
        foreach (Match m in Regex.Matches(text, @"[\p{L}\p{N}]+"))
            if (m.Length >= MinWordLength) set.Add(m.Value);
        return set;
    }

    private static string StripAccents(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length);
        foreach (var ch in text.Normalize(System.Text.NormalizationForm.FormD))
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString();
    }

    /// <summary>True when the overlap of the two word sets is at least 70 % of the smaller one (and both have at least four words).</summary>
    public static bool AreSameStory(HashSet<string> a, HashSet<string> b)
    {
        var numbersA = a.Where(w => w.StartsWith(NumberPrefix, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var numbersB = b.Where(w => w.StartsWith(NumberPrefix, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        // Prefer retaining a possibly related headline over hiding a different
        // episode, date, percentage or quantity. Exact-title dedup is separate.
        if (!numbersA.SetEquals(numbersB)) return false;
        int countA = a.Count - numbersA.Count, countB = b.Count - numbersB.Count;
        if (countA < MinWords || countB < MinWords) return false;
        var common = (countA <= countB ? a.Where(b.Contains) : b.Where(a.Contains))
            .Count(w => !w.StartsWith(NumberPrefix, StringComparison.Ordinal));
        return common >= Math.Min(countA, countB) * Threshold;
    }
}
