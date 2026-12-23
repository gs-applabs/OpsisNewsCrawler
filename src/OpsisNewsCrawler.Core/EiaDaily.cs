using System.Globalization;
using System.Text.RegularExpressions;

namespace OpsisNewsCrawler.Core;

/// <summary>
/// Daily Brent, WTI and Henry Hub prices from the U.S. Energy Information Administration's public history pages (eia.gov, US government data,
/// robots.txt allows the dnav pages). It is the fallback when FRED answers with a bot-check page instead of its CSV (seen 2026-10-21) and Pyth
/// needs a key. The pages list one row per week, so the newest prices are a few days old.
/// </summary>
public static class EiaDaily
{
    public static readonly IReadOnlyDictionary<string, string> Pages = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["DCOILBRENTEU"] = "https://www.eia.gov/dnav/pet/hist/RBRTED.htm",
        ["DCOILWTICO"] = "https://www.eia.gov/dnav/pet/hist/RWTCD.htm",
        ["DHHNGSP"] = "https://www.eia.gov/dnav/ng/hist/rngwhhdD.htm",
    };

    // Link-only: the newer daily snapshot carries third-party licensed data.
    // It is never fetched by the application, never admitted to a quote cache.
    public const string PublicDailyReference = "https://www.eia.gov/todayinenergy/prices.php";

    private static readonly Regex Row = new(
        @"<td\b[^>]*\bclass\s*=\s*['""]B6['""][^>]*>[^<]*?(?<y>\d{4})\s+(?<m1>[A-Za-z]{3})-\s*(?<d1>\d{1,2})\s+to\s+(?<m2>[A-Za-z]{3})-\s*(?<d2>\d{1,2})\s*</td>(?<cells>(?:\s*<td\b[^>]*\bclass\s*=\s*['""]B3['""][^>]*>[^<]*</td>){1,5})",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));

    private static readonly Regex Cell = new(@"<td\b[^>]*\bclass\s*=\s*['""]B3['""][^>]*>([^<]*)</td>",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    /// <summary>Every daily value of the page, oldest first (weeks are Monday to Friday; empty cells and "NA" are skipped).</summary>
    public static List<(DateTime Day, decimal Value)> Parse(string html)
    {
        var result = new Dictionary<DateTime,decimal>();
        var conflicts = new HashSet<DateTime>();
        try
        {
            foreach (Match m in Row.Matches(html))
            {
                if (!DateTime.TryParseExact($"{m.Groups["y"].Value} {m.Groups["m1"].Value} {m.Groups["d1"].Value}", "yyyy MMM d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var monday) ||
                    monday.DayOfWeek != DayOfWeek.Monday || monday > DateTime.MaxValue.AddDays(-4)) continue;
                // Validate both ends of the published Mon-Fri range. Derive
                // Friday from Monday so December/January rows keep the correct year.
                var friday = monday.AddDays(4);
                if (!friday.ToString("MMM", CultureInfo.InvariantCulture).Equals(m.Groups["m2"].Value, StringComparison.OrdinalIgnoreCase) ||
                    !int.TryParse(m.Groups["d2"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var endDay) ||
                    endDay != friday.Day) continue;
                var i = 0;
                foreach (Match c in Cell.Matches(m.Groups["cells"].Value))
                {
                    var text = System.Net.WebUtility.HtmlDecode(c.Groups[1].Value).Trim();
                    var day = monday.AddDays(i++);
                    if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) || v <= 0) continue;
                    if (result.TryGetValue(day, out var previous) && previous != v) conflicts.Add(day);
                    else result[day] = v;
                }
            }
        }
        catch (RegexMatchTimeoutException) { return new(); }
        return result.Where(p => !conflicts.Contains(p.Key)).OrderBy(p => p.Key)
            .Select(p => (p.Key, p.Value)).ToList();
    }

    /// <summary>The newest price of a series with its change against the previous day, or null.</summary>
    public static MarketQuote? Latest(QuoteInstrument inst, string html)
    {
        return Latest(inst,Parse(html).Where(p=>p.Day.Date<=DateTime.UtcNow.Date).OrderBy(p=>p.Day).ToList());
    }

    internal static MarketQuote? Latest(QuoteInstrument inst,IReadOnlyList<(DateTime Day,decimal Value)> points)
    {
        if(points.Count==0)return null;
        var last = points[^1];
        decimal? change = points.Count > 1 && points[^2].Value > 0 ? Math.Round((last.Value - points[^2].Value) / points[^2].Value * 100, 2) : null;
        return new MarketQuote(inst.Symbol, inst.NameEn, last.Value, change, new DateTimeOffset(last.Day, TimeSpan.Zero), Delayed: true) { InstrumentKey = QuoteService.KeyOf(inst), Basis = MarketPriceBasis.Spot, ObservationProvider = "EIA" };
    }
}
