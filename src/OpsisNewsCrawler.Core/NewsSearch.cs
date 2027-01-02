namespace OpsisNewsCrawler.Core;

/// <summary>What to look for in the news the program already holds (N10). Every empty field is ignored.</summary>
public sealed record NewsQuery(string? Text = null, DateTimeOffset? From = null, DateTimeOffset? To = null, string? Source = null, TopicWatch? Topic = null);

/// <summary>
/// N10/N39: shared search and ranking over headlines and summaries. The optional archive can
/// prefilter with a bounded in-memory substring index; exact matching and ranking stay here.
/// </summary>
public static class NewsSearch
{
    public const int MaxResults = 300;

    internal const int MaxScannedNews = 5000;

    public static IReadOnlyList<NewsItem> Find(IEnumerable<NewsItem> news, NewsQuery query) =>
        FindBounded(news, query, MaxResults);

    // Analytics must count the bounded matching population, not just the first display page.
    internal static IReadOnlyList<NewsItem> FindBounded(IEnumerable<NewsItem> news, NewsQuery query, int limit)
        => Rank(news,query,limit,MaxScannedNews);

    // Keep the live revision authoritative even when it no longer matches
    // the query. A stale archive revision must not reappear as a current hit.
    internal static IReadOnlyList<NewsItem> FindAvailable(IEnumerable<NewsItem> live,IEnumerable<NewsItem> archived,NewsQuery query)
    {
        var current=live.Where(n=>n.Kind==NewsItemKind.News&&!string.IsNullOrWhiteSpace(n.Title)).Take(MaxScannedNews);
        var retained=archived.Where(n=>n.Kind==NewsItemKind.News&&!string.IsNullOrWhiteSpace(n.Title)).Take(NewsArchive.MaxItems);
        return Rank(current.Concat(retained).DistinctBy(StoryGrouping.ReportId,StringComparer.Ordinal),
            query,MaxResults,MaxScannedNews+NewsArchive.MaxItems);
    }

    private static IReadOnlyList<NewsItem> Rank(IEnumerable<NewsItem> news,NewsQuery query,int limit,int scanLimit)
    {
        ArgumentNullException.ThrowIfNull(news);
        ArgumentNullException.ThrowIfNull(query);
        var terms = Terms(query.Text);
        var scored = new List<(NewsItem Item, int Score)>();
        foreach (var item in news.Where(n => n.Kind == NewsItemKind.News).Take(scanLimit))
        {
            if (query.From is { } from && item.PublishedAt < from) continue;
            if (query.To is { } to && item.PublishedAt > to) continue;
            if (!string.IsNullOrWhiteSpace(query.Source) && !string.Equals(item.Source, query.Source, StringComparison.OrdinalIgnoreCase)) continue;
            var score = 0;
            if (terms.Length > 0)
            {
                var title = NormalizeText(item.Title);
                var body = NormalizeText(item.Summary ?? "");
                var ok = true;
                foreach (var t in terms)
                {
                    var inTitle = title.Contains(t, StringComparison.Ordinal);
                    if (!inTitle && !body.Contains(t, StringComparison.Ordinal)) { ok = false; break; }
                    score += inTitle ? 3 : 1;
                }
                if (!ok) continue;
            }
            scored.Add((item, score));
        }
        IEnumerable<NewsItem> ranked = scored.OrderByDescending(x => x.Score).ThenByDescending(x => x.Item.PublishedAt).Select(x => x.Item);
        if (query.Topic is { } topic)
        {
            var snapshot=ranked.ToArray();
            var matched=TopicMatcher.MatchedItems(snapshot,new[]{topic},scanLimit:scanLimit);
            ranked=snapshot.Where(matched.Contains);
        }
        return ranked.DistinctBy(StoryGrouping.ReportId,StringComparer.Ordinal)
            .Take(Math.Clamp(limit,1,scanLimit)).ToArray();
    }

    private static string NormalizeText(string text) => Breaking.Normalize(text).ToLowerInvariant();

    // N39: hashed bigram postings. Collisions only admit extra candidates; Find verifies
    // every term exactly. Fixed bucket count bounds memory regardless of vocabulary or language.
    // 1024 * ceil(5000 / 64) * 8 = 647168 bytes of postings at the archive cap.
    internal sealed class ArchiveIndex
    {
        private const int BucketCount = 1024;
        private readonly NewsItem[] items;
        private readonly int words;
        private readonly ulong[] postings;

        internal ArchiveIndex(NewsItem[] items)
        {
            this.items = items;
            words = (items.Length + 63) / 64;
            postings = new ulong[BucketCount * words];
            for (var i = 0; i < items.Length; i++)
            {
                Add(NormalizeText(items[i].Title), i);
                Add(NormalizeText(items[i].Summary ?? ""), i);
            }
        }

        private static int Bucket(char a, char b) => ((a * 397) ^ b) & (BucketCount - 1);

        private void Add(string text, int item)
        {
            for (var i = 1; i < text.Length; i++)
                postings[Bucket(text[i - 1], text[i]) * words + item / 64] |= 1UL << (item % 64);
        }

        internal IEnumerable<NewsItem> Candidates(string[] terms)
        {
            if (terms.Length == 0) return items;
            var buckets = new HashSet<int>();
            foreach (var term in terms)
                for (var i = 1; i < term.Length; i++)
                    buckets.Add(Bucket(term[i - 1], term[i]));
            var matches = new List<NewsItem>();
            for (var w = 0; w < words; w++)
            {
                var bits = ulong.MaxValue;
                foreach (var bucket in buckets)
                {
                    bits &= postings[bucket * words + w];
                    if (bits == 0) break;
                }
                while (bits != 0)
                {
                    var bit = System.Numerics.BitOperations.TrailingZeroCount(bits);
                    var index = w * 64 + bit;
                    if (index < items.Length) matches.Add(items[index]);
                    bits &= bits - 1;
                }
            }
            return matches;
        }
    }

    internal static string[] Terms(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? Array.Empty<string>()
            : NormalizeText(text.Length > 200 ? text[..200] : text)
                .Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length >= 2).Distinct().Take(8).ToArray();
}
