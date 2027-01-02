using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>A headline that changed at the same address (N07), seen only in what the feed delivered.</summary>
public sealed record ArticleChange(string Url, string OldTitle, string NewTitle, bool SummaryChanged, DateTimeOffset SeenAt);

public sealed record ArchivedStory(string Title, string Url, string Source, DateTimeOffset PublishedAt, string? Summary, DateTimeOffset SeenAt);

/// <summary>
/// N39 (and N07): an optional local archive of headlines and summaries for offline search, switched off unless the user turns it on.
/// It keeps at most <see cref="MaxItems"/> stories for <see cref="RetentionDays"/> days, only data the feeds delivered, writes at most once every
/// <see cref="WriteInterval"/> (and when asked to flush) and never fetches anything. Changes of a headline at the same address are recorded as they are seen.
/// </summary>
public sealed class NewsArchive
{
    public const int MaxItems = 5000, RetentionDays = 30, MaxChanges = 200;
    private const int MaxFileBytes = 32 * 1024 * 1024;
    public static readonly TimeSpan WriteInterval = TimeSpan.FromMinutes(10);

    private readonly string path;
    private readonly object gate = new();
    private readonly Dictionary<string, ArchivedStory> stories = new(StringComparer.Ordinal);
    private readonly List<ArticleChange> changes = new();
    private DateTimeOffset lastWrite = DateTimeOffset.MinValue;
    private bool dirty;
    private bool saveBlocked;
    private NewsSearch.ArchiveIndex? searchIndex;

    public static string DefaultPath => Path.Combine(
        CrawlerDataPaths.Root, "news-archive.json");

    private sealed record File_(List<ArchivedStory> Stories, List<ArticleChange> Changes);

    public NewsArchive(string? path = null)
    {
        this.path = path ?? DefaultPath;
        Load();
    }

    public int Count { get { lock (gate) return stories.Count; } }

    public IReadOnlyList<ArticleChange> Changes { get { lock (gate) return changes.OrderByDescending(c => c.SeenAt).ToArray(); } }

    /// <summary>Observed feed revisions for one exact article address, not fact verification.
    /// No new fetch and no separate archive; return a bounded snapshot of the existing records.</summary>
    public IReadOnlyList<ArticleChange> ChangesFor(string? url)
    {
        if (!NetGuard.IsPublicHttpUrl(url) || StoryGrouping.CanonicalReportUrl(url) is not { } key)
            return Array.Empty<ArticleChange>();
        lock (gate)
            return changes.Where(c => string.Equals(StoryGrouping.CanonicalReportUrl(c.Url), key, StringComparison.Ordinal))
                .OrderByDescending(c => c.SeenAt).ToArray();
    }

    /// <summary>Adds the new stories, records changed headlines and prunes; writes only when something changed and the interval has passed.</summary>
    public void Observe(IEnumerable<NewsItem> news, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(news);
        lock (gate)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in news.Where(n => n.Kind == NewsItemKind.News && NetGuard.IsPublicHttpUrl(n.Url) && !string.IsNullOrWhiteSpace(n.Title)).Take(MaxItems))
            {
                var key = StoryGrouping.CanonicalReportUrl(item.Url);
                // One observation per address per snapshot; duplicate syndicated
                // rows in the same refresh are not sequential revisions.
                if (key is null || !seen.Add(key)) continue;
                var summary = item.Summary is { Length: > 600 } s ? s[..600] : item.Summary;
                if (stories.TryGetValue(key, out var old))
                {
                    // An out-of-order observation cannot reverse the stored revision.
                    if(now<old.SeenAt)continue;
                    var titleChanged = !string.Equals(old.Title, item.Title, StringComparison.Ordinal);
                    var summaryChanged = !string.Equals(old.Summary ?? "", summary ?? "", StringComparison.Ordinal);
                    if(!titleChanged&&!summaryChanged)
                    {
                        // Retention is based on actual last observation, not the
                        // last text edit. Refresh metadata without inventing a revision.
                        var next=old with{SeenAt=now,Source=item.Source,PublishedAt=item.PublishedAt};
                        if(next==old)continue;
                        stories[key]=next;
                        if(next.Source!=old.Source||next.PublishedAt!=old.PublishedAt)searchIndex=null;
                        dirty=true;
                        continue;
                    }
                    changes.Add(new ArticleChange(item.Url, old.Title, item.Title, summaryChanged, now));
                    if (changes.Count > MaxChanges) changes.RemoveRange(0, changes.Count - MaxChanges);
                }
                stories[key] = new ArchivedStory(item.Title, item.Url, item.Source, item.PublishedAt, summary, now);
                searchIndex = null;
                dirty = true;
            }
            Prune(now);
            if (dirty && now - lastWrite >= WriteInterval) Write(now);
        }
    }

    /// <summary>Same matching and ranking as live news; build the bounded index only on demand.</summary>
    public IReadOnlyList<NewsItem> Search(NewsQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var terms = NewsSearch.Terms(query.Text);
        IEnumerable<NewsItem> candidates;
        lock (gate)
        {
            if (terms.Length == 0) candidates = Snapshot();
            else candidates = (searchIndex ??= new NewsSearch.ArchiveIndex(Snapshot())).Candidates(terms);
        }
        return NewsSearch.Find(candidates, query);
    }

    /// <summary>Combine current news and the existing archive for a single
    /// ranked, deduplicated search. No fetch, mutation, or extra index.
    /// Caller must respect the archive opt-in.</summary>
    public IReadOnlyList<NewsItem> SearchAvailable(IEnumerable<NewsItem> live,NewsQuery query)
    {
        NewsItem[] retained;
        lock(gate)retained=Snapshot();
        return NewsSearch.FindAvailable(live,retained,query);
    }

    /// <summary>Bounded publication-date selection before display pagination.
    /// No new fetch and no extra store. The caller must respect archive opt-in.</summary>
    public IReadOnlyList<NewsItem> BetweenDates(DateOnly first,DateOnly last)
    {
        if(last<first)return Array.Empty<NewsItem>();
        lock(gate)
            return Snapshot().Where(n=>NewsDigest.InPeriod(n,first,last))
                .OrderByDescending(n=>n.PublishedAt).ToArray();
    }

    private NewsItem[] Snapshot() =>
        stories.Values.Select(a => new NewsItem(a.Title, a.Url, a.Source, a.PublishedAt, a.Summary)).ToArray();

    public void Flush(DateTimeOffset now) { lock (gate) if (dirty) Write(now); }

    /// <summary>Removes everything, also from the disk (the user switched the archive off).</summary>
    public void Clear()
    {
        lock (gate)
        {
            stories.Clear(); changes.Clear(); searchIndex = null; dirty = false;
            try { File.Delete(path); saveBlocked = false; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private void Prune(DateTimeOffset now)
    {
        var cutoff = now.AddDays(-RetentionDays);
        foreach (var key in stories.Where(p => p.Value.SeenAt < cutoff).Select(p => p.Key).ToList()) { stories.Remove(key); searchIndex = null; dirty = true; }
        if (changes.RemoveAll(c => c.SeenAt < cutoff) > 0) dirty = true;
        if (stories.Count <= MaxItems) return;
        foreach (var key in stories.OrderBy(p => p.Value.SeenAt).Take(stories.Count - MaxItems).Select(p => p.Key).ToList()) { stories.Remove(key); searchIndex = null; dirty = true; }
    }

    private void Write(DateTimeOffset now)
    {
        if (saveBlocked) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            SafeFile.WriteAllText(path, JsonSerializer.Serialize(new File_(stories.Values.ToList(), changes)));
            lastWrite = now;
            dirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An archive that cannot be written must not disturb the ticker; it is retried later.
        }
    }

    private void Load()
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return;
            var data = BoundedLocalFile.ReadJson<File_>(path, MaxFileBytes) ?? throw new JsonException("archive cannot be null");
            foreach (var s in (data.Stories ?? new()).Where(s => s is not null &&
                NetGuard.IsPublicHttpUrl(s.Url) && !string.IsNullOrWhiteSpace(s.Title)).Take(MaxItems)
                .OrderByDescending(s => s.SeenAt))
            {
                var key = StoryGrouping.CanonicalReportUrl(s.Url);
                if (key is null) continue;
                stories.TryAdd(key, s with
                {
                    Source = s.Source ?? "",
                    Summary = s.Summary is { Length: > 600 } summary ? summary[..600] : s.Summary
                });
            }
            changes.AddRange((data.Changes ?? new()).Where(c => c is not null &&
                NetGuard.IsPublicHttpUrl(c.Url) && !string.IsNullOrWhiteSpace(c.OldTitle) &&
                !string.IsNullOrWhiteSpace(c.NewTitle)).TakeLast(MaxChanges));
            Prune(DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // Retain original data until explicit clear; do not overwrite damaged or oversized archives.
            saveBlocked = true;
        }
    }
}
