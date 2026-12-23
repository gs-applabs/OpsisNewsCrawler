using System.Net;
using System.Text.RegularExpressions;

namespace OpsisNewsCrawler.Core;

/// <summary>A bounded, local presentation profile for an existing Opsis widget.
/// The host still owns widget placement, windows, resize, monitor and lifecycle.
/// Crawler owns only the text rows; no parallel wallpaper/DeskStrip renderer.</summary>
public sealed class WidgetStudioProfile
{
    public string Layout { get; set; } = "headlines"; // headlines or context
    public int MaxItems { get; set; } = 12;
    public int FontScalePercent { get; set; } = 100;
    public bool ShowSource { get; set; }
    public bool ShowTime { get; set; }
    /// <summary>"theme" is the existing Crawler palette; "host" is the
    /// Opsis-provided accent when running as a trusted plugin. Standalone uses
    /// the local accent, without opening another settings file or process.</summary>
    public string AccentMode { get; set; } = "theme";
    /// <summary>Existing user-configured RSS category ID. Empty means the
    /// active ticker category. This is NOT IP, GPS or inferred geolocation.</summary>
    public string NewsCategoryId { get; set; } = "";
    public bool FollowWatchedTopicsOnly { get; set; }
}

public static class WidgetStudio
{
    public static readonly IReadOnlyList<string> Kinds =
        Array.AsReadOnly(new[] { "news", "markets", "weather", "breaking", "history" });

    public static WidgetStudioProfile Clean(WidgetStudioProfile? raw) => new()
    {
        Layout = raw?.Layout is "context" or "gallery" or "market-cards" or "weather-cards" ? raw.Layout : "headlines",
        MaxItems = Math.Clamp(raw?.MaxItems ?? 12, 3, 30),
        FontScalePercent = Math.Clamp(raw?.FontScalePercent ?? 100, 80, 160),
        ShowSource = raw?.ShowSource ?? false,
        ShowTime = raw?.ShowTime ?? false,
        AccentMode = raw?.AccentMode == "host" ? "host" : "theme",
        NewsCategoryId = CleanCategoryId(raw?.NewsCategoryId),
        FollowWatchedTopicsOnly = raw?.FollowWatchedTopicsOnly ?? false
    };

    public static Dictionary<string, WidgetStudioProfile> CleanAll(
        IDictionary<string, WidgetStudioProfile>? configured)
    {
        var result = new Dictionary<string, WidgetStudioProfile>(StringComparer.OrdinalIgnoreCase);
        if (configured is null) return result;
        foreach (var key in Kinds)
        {
            var candidate = configured.FirstOrDefault(kv =>
                string.Equals(key, kv.Key, StringComparison.OrdinalIgnoreCase));
            if (candidate.Key is not null)
            {
                var clean = Clean(candidate.Value);
                if (key == "history") clean.ShowTime = false; // historical year != publication time
                if (key != "news") { clean.NewsCategoryId = ""; clean.FollowWatchedTopicsOnly = false; }
                if (!CanUseGallery(key) && clean.Layout == "gallery") clean.Layout = "headlines";
                if (key != "markets" && clean.Layout == "market-cards") clean.Layout = "headlines";
                if (key != "weather" && clean.Layout == "weather-cards") clean.Layout = "headlines";
                result[key] = clean;
            }
        }
        return result;
    }

    /// <summary>Reuse the configured P2 watchlists and TopicMatcher; no additional topic store.
    /// When the filter is enabled and no enabled topic matches, return an empty snapshot.</summary>
    public static IReadOnlyList<NewsItem> FilterNews(IEnumerable<NewsItem> news,
        IEnumerable<TopicWatch> topics, WidgetStudioProfile? profile)
    {
        var candidates=news.Where(x=>x.Kind==NewsItemKind.News&&NetGuard.IsPublicHttpUrl(x.Url))
            .Take(1000).ToArray();
        if(!Clean(profile).FollowWatchedTopicsOnly)return candidates.Take(30).ToArray();
        // The dashboard display cap must not bias a widget's own ordering.
        var matched=TopicMatcher.MatchedItems(candidates,topics);
        return candidates.Where(matched.Contains).Take(30).ToArray();
    }

    public static string CleanCategoryId(string? categoryId)
    {
        if (string.IsNullOrWhiteSpace(categoryId)) return "";
        var text = categoryId.Trim();
        return text.Length is >= 1 and <= 64 &&
            text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? text : "";
    }

    public static bool CanUseGallery(string kind) =>
        kind is "news" or "breaking" or "history";

    public static bool CanUseMarketCards(string kind) =>
        string.Equals(kind, "markets", StringComparison.OrdinalIgnoreCase);

    public static bool CanUseWeatherCards(string kind) =>
        string.Equals(kind, "weather", StringComparison.OrdinalIgnoreCase);

    // Existing WeatherForDisplay rows only; no extra network, location or forecast inference.
    public static string WeatherCardText(string? title, string? summary, string? source,
        DateTimeOffset reportedAt, WidgetStudioProfile? configured, bool greek) =>
        WeatherCardText(title, summary, source, reportedAt, configured, greek, false);

    public static string WeatherCardText(string? title, string? summary, string? source,
        DateTimeOffset reportedAt, WidgetStudioProfile? configured, bool greek, bool localized)
    {
        var p = Clean(configured);
        var heading = CleanText(title, 160);
        var detail = CleanText(summary, 170);
        var lines = new List<string> { heading };
        if (detail.Length > 0 && !string.Equals(heading, detail, StringComparison.OrdinalIgnoreCase))
            lines.Add(detail);
        if (p.ShowSource && !string.IsNullOrWhiteSpace(source))
            lines.Add(CleanText(source, 38));
        if (p.ShowTime && reportedAt != DateTimeOffset.MinValue &&
            reportedAt <= DateTimeOffset.UtcNow.AddMinutes(5))
            lines.Add((localized ? Loc.T("widget.reportedTime") + " " : greek ? "Χρόνος αναφοράς: " : "Reported time: ") +
                reportedAt.ToLocalTime().ToString("dd/MM HH:mm"));
        return string.Join(Environment.NewLine, lines);
    }

    public static WidgetStudioProfile Resolve(
        IDictionary<string, WidgetStudioProfile>? configured, string kind)
    {
        if (!Kinds.Contains(kind, StringComparer.OrdinalIgnoreCase)) return Clean(null);
        if (CleanAll(configured).TryGetValue(kind, out var p)) return p;
        // A missing profile is an unconfigured widget, not an instruction to
        // overwrite an existing user's chosen layout. Ready-to-use cards share
        // the existing five widget kinds and never open windows automatically.
        return kind.ToLowerInvariant() switch
        {
            "news" => new() { Layout = "gallery", MaxItems = 8, ShowSource = true, ShowTime = true },
            "markets" => new() { Layout = "market-cards", MaxItems = 10, ShowSource = true, ShowTime = true },
            "weather" => new() { Layout = "weather-cards", MaxItems = 6, ShowSource = true, ShowTime = true },
            "breaking" => new() { Layout = "gallery", MaxItems = 6, ShowSource = true, ShowTime = true },
            "history" => new() { Layout = "gallery", MaxItems = 8, ShowSource = true, ShowTime = false },
            _ => Clean(null)
        };
    }

    public static string Title(string kind) => kind.ToLowerInvariant() switch
    {
        "news" => Loc.T("nav.news"),
        "markets" => Loc.T("tab.markets"),
        "weather" => Loc.T("tab.weather"),
        "breaking" => Loc.T("tab.breaking"),
        "history" => Loc.T("widget.title.history"),
        _ => kind
    };

    public static string Title(string kind, bool greek) => (kind.ToLowerInvariant(), greek) switch
    {
        ("news", true) => "Ειδήσεις", ("news", false) => "News",
        ("markets", true) => "Αγορές", ("markets", false) => "Markets",
        ("weather", true) => "Καιρός", ("weather", false) => "Weather",
        ("breaking", true) => "Έκτακτες", ("breaking", false) => "Breaking",
        ("history", true) => "Σαν Σήμερα", ("history", false) => "On This Day",
        _ => kind
    };

    /// <summary>
    /// A market card from the exact NewsItem produced by the existing QuoteService.
    /// Delayed/daily/change-from-open labels are already part of NewsItem.Title,
    /// so do not discard those distinctions or claim that a quote is realtime.
    /// No HTTP, trading APIs, portfolio mutations or second quote scheduler.
    /// </summary>
    public static string MarketCardText(string? instrument, string? quoteText,
        DateTimeOffset asOf, int trend, WidgetStudioProfile? configured, bool greek) =>
        MarketCardText(instrument, quoteText, asOf, trend, configured, greek, false);

    public static string MarketCardText(string? instrument, string? quoteText,
        DateTimeOffset asOf, int trend, WidgetStudioProfile? configured, bool greek, bool localized)
    {
        var p = Clean(configured);
        var symbol = CleanText(instrument, 72);
        var price = CleanText(quoteText, 190);
        var direction = trend switch
        {
            > 0 => "↑ ", < 0 => "↓ ", _ => "• "
        };
        var result = new List<string>();
        if (symbol.Length > 0) result.Add(symbol);
        result.Add(direction + price);
        if (p.ShowTime && asOf != DateTimeOffset.MinValue &&
            asOf <= DateTimeOffset.UtcNow.AddMinutes(5))
            result.Add((localized ? Loc.T("widget.lastReported") + " " : greek ? "Τελευταία αναφορά: " : "Last reported: ") +
                asOf.ToLocalTime().ToString("dd/MM/yyyy HH:mm"));
        return string.Join(Environment.NewLine, result);
    }

    /// <summary>Deterministic, text-only gallery cards. Summaries and metadata
    /// are clipped and stripped of control characters; no remote images or HTML
    /// are fetched or evaluated as part of desktop widget rendering.</summary>
    public static string GalleryCardText(string? title, string? summary, string? source,
        DateTimeOffset publishedAt, WidgetStudioProfile? configured,
        bool greek, bool breaking, bool history, int relatedReports = 0) =>
        GalleryCardText(title, summary, source, publishedAt, configured, greek, breaking, history, relatedReports, false);

    public static string GalleryCardText(string? title, string? summary, string? source,
        DateTimeOffset publishedAt, WidgetStudioProfile? configured,
        bool greek, bool breaking, bool history, int relatedReports, bool localized)
    {
        var p = Clean(configured);
        var heading = CleanText(title, 110);
        var teaser = CleanText(summary, 170);
        if (string.Equals(teaser, heading, StringComparison.OrdinalIgnoreCase))
            teaser = "";
        var metadata = new List<string>(2);
        if (p.ShowSource && !string.IsNullOrWhiteSpace(source))
            metadata.Add(CleanText(source, 38));
        if (p.ShowTime && !history && publishedAt != DateTimeOffset.MinValue &&
            publishedAt <= DateTimeOffset.UtcNow.AddMinutes(5) &&
            DateTimeOffset.UtcNow - publishedAt <= TimeSpan.FromDays(30))
            metadata.Add(publishedAt.ToLocalTime().ToString("HH:mm"));
        var lead = breaking ? (localized ? Loc.T("widget.banner") + "  ·  " : greek ? "ΕΚΤΑΚΤΟ  ·  " : "BREAKING  ·  ") : "";
        var lines = new List<string> { lead + heading };
        if (teaser.Length != 0) lines.Add(teaser);
        // StoryReports are publication records, NOT fact-check confirmation.
        // Never label them as independently verified sources.
        if (p.ShowSource && relatedReports > 1 && !history)
            metadata.Add(localized ? Loc.T("widget.relatedReports", Math.Clamp(relatedReports, 2, 99))
                : $"{Math.Clamp(relatedReports, 2, 99)} " + (greek ? "συναφείς καταγραφές" : "related reports"));
        if (metadata.Count != 0) lines.Add(string.Join("  ·  ", metadata));
        return string.Join("\n", lines);   // "\n" on every platform: a WinForms label breaks on it, and the text never carries a CR
    }

    private static string CleanText(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var clipped = value.Length > 4096 ? value[..4096] : value;
        var decoded = WebUtility.HtmlDecode(clipped);
        // Display only safe plain text, never HTML/WebView content in the
        // background desktop widget. The input size and match length are bounded.
        string plain;
        try
        {
            plain = Regex.Replace(decoded, @"<[^<>]{0,256}>", " ",
                RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
        }
        catch (RegexMatchTimeoutException)
        {
            // RSS payload is untrusted. A regex timeout must not crash
            // the always-visible desktop widget.
            plain = decoded.Replace('<', ' ').Replace('>', ' ');
        }
        var s = new string(plain.Trim().Select(ch => char.IsControl(ch) ? ' ' : ch).ToArray());
        s = string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return s.Length > max ? s[..(max - 1)] + "…" : s;
    }

    /// <summary>One text row. Times are explicit local clock times, never
    /// ambiguous 'today' labels for historical events or fake verification scores.</summary>
    public static string FormatMarketLine(NewsItem item, WidgetStudioProfile? configured)
    {
        var identity = CleanText(item.Source, 72);
        var price = CleanText(item.Title, 190);
        var text = identity.Length == 0 ? price : identity + " · " + price;
        var profile = Clean(configured);
        if (profile.Layout == "context" && profile.ShowTime && item.PublishedAt != DateTimeOffset.MinValue &&
            item.PublishedAt <= DateTimeOffset.UtcNow.AddMinutes(5))
            text += " · " + item.PublishedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        return text;
    }

    public static string FormatLine(string? title, string? source,
        DateTimeOffset publishedAt, WidgetStudioProfile? configured, bool allowTime = true)
    {
        var p = Clean(configured);
        var headline = CleanText(title, 160);
        if (p.Layout == "headlines") return headline;
        var metadata = new List<string>(2);
        if (p.ShowSource && !string.IsNullOrWhiteSpace(source))
        {
            var label = CleanText(source, 38);
            if (label.Length > 0) metadata.Add(label);
        }
        if (allowTime && p.ShowTime && publishedAt != DateTimeOffset.MinValue &&
            publishedAt <= DateTimeOffset.UtcNow.AddMinutes(5) &&
            DateTimeOffset.UtcNow - publishedAt <= TimeSpan.FromDays(30))
            metadata.Add(publishedAt.ToLocalTime().ToString("HH:mm"));
        var prefix = string.Join(" · ", metadata);
        return prefix.Length == 0 ? headline : prefix + "  —  " + headline;
    }
}
