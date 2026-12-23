using System.Globalization;
using System.Text;

namespace OpsisNewsCrawler.Core;

/// <summary>Local, user-defined topic and region rules. No remote classification or telemetry.</summary>
public sealed class TopicWatch
{
    /// <summary>Stable identity (N01): survives renames and reordering, so filters and exports can refer to a topic. Older settings get one on load.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Terms { get; set; } = new();
    public string Region { get; set; } = "";
    public bool Enabled { get; set; } = true;

    /// <summary>Editable copy; preserve the stable identity across unrelated settings saves.</summary>
    public TopicWatch Clone() => new()
    {
        Id = Id, Name = Name, Region = Region, Enabled = Enabled,
        Terms = (Terms ?? new()).ToList()
    };

    /// <summary>Gives every topic a unique short id; keeps the ones that are already valid and unique.</summary>
    public static void EnsureStableIds(IList<TopicWatch> topics)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in topics)
        {
            var id = (t.Id ?? "").Trim();
            if (id.Length is < 4 or > 32 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') || !seen.Add(id))
            {
                do id = Guid.NewGuid().ToString("N")[..12]; while (!seen.Add(id));
            }
            t.Id = id;
        }
    }
}

public sealed record TopicMatch(TopicWatch Topic, NewsItem Item, int Score)
{
    // Explain the existing deterministic relevance score, not a confidence
    // estimate or a remotely inferred identity/location.
    public IReadOnlyList<string> MatchedTerms { get; init; }=Array.Empty<string>();
    public bool RegionMatched { get; init; }
}

/// <summary>Optional narrowing of the matches (N01). Every field that is null/empty is ignored.</summary>
public sealed record TopicFilter(IReadOnlySet<string>? TopicIds = null, string? Region = null, int MinScore = 0, string? Source = null, DateTimeOffset? Since = null);

public static class TopicMatcher
{
    public static IReadOnlyList<TopicMatch> Find(IEnumerable<NewsItem> news, IEnumerable<TopicWatch> topics, TopicFilter? filter = null) =>
        Match(news,topics,filter).OrderByDescending(x=>x.Score).ThenByDescending(x=>x.Item.PublishedAt).Take(300).ToArray();

    /// <summary>Filter every bounded archive row, not just the highest-scoring
    /// 300 matches displayed by the research dashboard.</summary>
    internal static IReadOnlySet<NewsItem> MatchedItems(IEnumerable<NewsItem> news,IEnumerable<TopicWatch> topics,TopicFilter? filter=null)=>
        Match(news,topics,filter).Select(m=>m.Item).ToHashSet();

    private static IEnumerable<TopicMatch> Match(IEnumerable<NewsItem> news,IEnumerable<TopicWatch> topics,TopicFilter? filter)
    {
        // Terms and regions are normalised once, not once per story (1000 stories x 50 topics x 20 terms); null terms from a hand-edited config are ignored.
        var catalog = topics.Where(t => t.Enabled && !string.IsNullOrWhiteSpace(t.Name))
            .Take(50)
            .Select(t => (Topic: t,
                Terms: (t.Terms??new()).Where(x=>x is not null&&x.Trim().Length>=3).Take(20)
                    .Select(x=>(Original:x.Trim(),Key:Breaking.Normalize(x.Trim()).ToLowerInvariant().Trim()))
                    .Where(x=>x.Key.Length>=3).GroupBy(x=>x.Key,StringComparer.Ordinal).Select(g=>g.First()).ToArray(),
                Region: Breaking.Normalize((t.Region ?? "").Trim()).ToLowerInvariant(),
                RegionUsable: (t.Region ?? "").Trim().Length > 1))
            .ToArray();
        foreach(var item in news.Where(n=>n.Kind==NewsItemKind.News).Take(NewsSearch.MaxScannedNews))
        {
            var content = Breaking.Normalize(item.Title + " " + (item.Summary ?? "")).ToLowerInvariant();
            foreach (var entry in catalog)
            {
                if (entry.Terms.Length == 0) continue;
                var hit=entry.Terms.Where(t=>content.Contains(t.Key,StringComparison.Ordinal)).Select(t=>t.Original).ToArray();
                if(hit.Length==0)continue;
                // Region is only a textual relevance hint, not a verified geolocation.
                var regionMatch=entry.RegionUsable&&entry.Region.Length>1&&content.Contains(entry.Region,StringComparison.Ordinal);
                var match=new TopicMatch(entry.Topic,item,Math.Min(100,hit.Length*20+(regionMatch?15:0)))
                    {MatchedTerms=hit,RegionMatched=regionMatch};
                if(filter is null||Passes(match,filter))yield return match;
            }
        }
    }

    private static bool Passes(TopicMatch m, TopicFilter f) =>
        (f.TopicIds is not { Count: > 0 } || (!string.IsNullOrEmpty(m.Topic.Id) && f.TopicIds.Contains(m.Topic.Id)))
        && m.Score >= f.MinScore
        && (f.Since is null || m.Item.PublishedAt >= f.Since)
        && (string.IsNullOrWhiteSpace(f.Source) || string.Equals(m.Item.Source, f.Source, StringComparison.OrdinalIgnoreCase))
        && (string.IsNullOrWhiteSpace(f.Region) || string.Equals((m.Topic.Region ?? "").Trim(), f.Region.Trim(), StringComparison.OrdinalIgnoreCase));
}
