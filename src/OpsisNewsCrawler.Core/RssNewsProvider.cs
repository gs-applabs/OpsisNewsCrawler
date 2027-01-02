using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace OpsisNewsCrawler.Core;

/// <summary>The answer of <see cref="RssNewsProvider.TestAsync"/>.</summary>
public sealed record FeedTestResult(bool Ok, int Count, DateTimeOffset? Newest, string Error);

/// <summary>Display can retain failed-source rows; validated observations cannot.</summary>
public sealed record RssRefreshSnapshot(IReadOnlyList<NewsItem> Items,IReadOnlyList<NewsItem> ValidatedItems,
    IReadOnlyList<NewsItem> ValidatedReports,IReadOnlyList<string> FailedFeeds,int RequestedCount,int ValidatedCount)
{
    // A successful HTTP response (including 304) is an observation.
    // Reusing a healthy cached feed is not a new observation.
    public IReadOnlyList<NewsItem> ObservedReports {get;init;}=Array.Empty<NewsItem>();
    public int ObservedCount {get;init;}
}

/// <summary>Health of one feed URL: last success, last attempt, failures in a row and the last error message.</summary>
public sealed record FeedHealth(string Url, DateTimeOffset? LastOk, DateTimeOffset? LastTry, int ConsecutiveFailures, string? LastError, DateTimeOffset? NextRetryAt = null, DateTimeOffset? NewestItemAt = null, DateTimeOffset? FailureSince = null);

/// <summary>
/// Downloads and parses RSS 2.0 / Atom feeds. A failing feed never breaks the others.
/// </summary>
public sealed class RssNewsProvider : IDisposable
{
    private const long MaxFeedBytes = 5 * 1024 * 1024;
    public const int MaxConcurrentFeeds = 6;
    public const int MaxConcurrentPerHost = 2;
    // Instance-wide budgets: concurrent category refreshes and manual tests
    // use the same provider limits. Fixed host stripes bound semaphore memory.
    private readonly SemaphoreSlim global = new(MaxConcurrentFeeds);
    private readonly SemaphoreSlim[] hostGates = Enumerable.Range(0, 64)
        .Select(_ => new SemaphoreSlim(MaxConcurrentPerHost)).ToArray();
    private async Task<T> WithBudgetAsync<T>(string url, Func<Task<T>> work, CancellationToken ct)
    {
        var host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.IdnHost : "";
        var gate = hostGates[(int)((uint)StringComparer.OrdinalIgnoreCase.GetHashCode(host) % (uint)hostGates.Length)];
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await global.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var active = Interlocked.Increment(ref activeRequests);
                int previous;
                while ((previous = Volatile.Read(ref peakRequests)) < active &&
                       Interlocked.CompareExchange(ref peakRequests, active, previous) != previous) { }
                try { return await work().ConfigureAwait(false); }
                finally { Interlocked.Decrement(ref activeRequests); }
            }
            finally { global.Release(); }
        }
        finally { gate.Release(); }
    }

    private int activeRequests;
    private int peakRequests;
    /// <summary>Peak concurrent feed downloads since construction, for diagnostics.</summary>
    public int PeakConcurrentRequests => Volatile.Read(ref peakRequests);
    private long downloadedBytes;
    /// <summary>Approximate successful RSS bytes received by this instance during its lifetime.</summary>
    public long DownloadedBytes => Interlocked.Read(ref downloadedBytes);
    private const int MaxTitleLength = 200;
    private const int MaxSummaryLength = 400;

    private readonly HttpClient http;
    private readonly TimeSpan requestDeadline;
    private readonly TimeProvider clock;
    private readonly object failLock = new();
    private List<string> failedFeeds = new();

    /// <summary>Names of the feeds that could not be downloaded in the last <see cref="FetchAsync"/> (network or server problem).</summary>
    public IReadOnlyList<string> LastFailedFeeds
    {
        get { lock (failLock) return failedFeeds.ToList(); }
    }

    private const int CachedItemsPerFeed = 50;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, FeedState> states = new(StringComparer.OrdinalIgnoreCase);

    private sealed class FeedState
    {
        public readonly SemaphoreSlim RefreshGate = new(1,1);
        public string? ETag;
        public string? LastModified;
        public List<NewsItem>? Items;
        public DateTimeOffset? LastOk;
        public DateTimeOffset? LastTry;
        public int ConsecutiveFailures;
        public DateTimeOffset? FailureSince;
        public string? LastError;
        public DateTimeOffset? NextRetryAt;

        public void MarkOk(DateTimeOffset now)
        {
            lock (this)
            {
                LastOk = LastTry = now; ConsecutiveFailures = 0; LastError = null; FailureSince = null;
                // N34: a source whose newest story is weeks old is asked less often (the cached stories are served meanwhile).
                NextRetryAt = Items is { Count: > 0 } items ? FeedRetryPolicy.QuietDelay(items.Max(i => i.PublishedAt), LastOk.Value) is { } quiet ? LastOk.Value + quiet : null : null;
            }
        }
        public void MarkFailed(DateTimeOffset now, string error, TimeSpan? retryAfter = null)
        {
            lock (this)
            {
                LastTry = now;
                FailureSince ??= now;
                ConsecutiveFailures = Math.Min(ConsecutiveFailures + 1, 30);
                LastError = error;
                NextRetryAt = LastTry.Value + FeedRetryPolicy.Delay(ConsecutiveFailures, retryAfter);
            }
        }
        public bool CoolingDown(DateTimeOffset now) => NextRetryAt is { } retry && retry > now;
    }

    /// <summary>How a source did in the last fetches (null times = never tried / never worked). For a "source health" display.</summary>
    public IReadOnlyList<FeedHealth> Health() => states.Select(kv =>
    {
        var s = kv.Value;
        lock (s) return new FeedHealth(kv.Key, s.LastOk, s.LastTry, s.ConsecutiveFailures, s.LastError, s.NextRetryAt,
            s.Items is { Count: > 0 } items ? items.Max(i => i.PublishedAt) : null, s.FailureSince);
    }).OrderBy(x => x.Url, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Release cached stories and retry state for feeds removed from the configuration.</summary>
    public void RetainSources(IEnumerable<string> configuredUrls)
    {
        var keep = configuredUrls.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in states.Keys)
            if (!keep.Contains(key)) states.TryRemove(key, out _);
    }

    public RssNewsProvider(HttpMessageHandler? handler = null, TimeSpan? requestDeadline = null)
        : this(handler, requestDeadline, TimeProvider.System) { }

    internal RssNewsProvider(HttpMessageHandler? handler, TimeSpan? requestDeadline, TimeProvider clock)
    {
        this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
        http = new HttpClient(handler ?? new RedirectGuardHandler());
        this.requestDeadline = requestDeadline ?? TimeSpan.FromSeconds(15);
        http.Timeout = this.requestDeadline;
        http.MaxResponseContentBufferSize = MaxFeedBytes;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; OpsisNewsCrawler/0.31.0)");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/rss+xml, application/atom+xml, application/xml, text/xml, */*");
    }

    public async Task<IReadOnlyList<NewsItem>> FetchAsync(
        IEnumerable<FeedSource> sources, int maxPerFeed, CancellationToken cancellationToken = default,
        int maxAgeHours = 168, bool newestFirst = false)
        => await FetchAsync(sources, maxPerFeed, cancellationToken, maxAgeHours, newestFirst, TimeSpan.Zero);

    /// <summary>For consumers of the same host-owned provider: reuse recently validated feeds between category refreshes.</summary>
    public async Task<IReadOnlyList<NewsItem>> FetchAsync(
        IEnumerable<FeedSource> sources, int maxPerFeed, CancellationToken cancellationToken,
        int maxAgeHours, bool newestFirst, TimeSpan reuseWithin)
        => (await FetchSnapshotAsync(sources,maxPerFeed,cancellationToken,maxAgeHours,newestFirst,reuseWithin)
            .ConfigureAwait(false)).Items;

    public async Task<RssRefreshSnapshot> FetchSnapshotAsync(IEnumerable<FeedSource> sources,int maxPerFeed,
        CancellationToken cancellationToken=default,int maxAgeHours=168,bool newestFirst=false,TimeSpan reuseWithin=default)
    {
        // Diagnostics belong to one completed refresh, not an interleaved
        // collection shared by simultaneous category requests.
        var failures = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var feeds = sources.Where(s => !string.IsNullOrWhiteSpace(s.Url))
            .DistinctBy(s => StoryGrouping.CanonicalReportUrl(s.Url)??s.Url,StringComparer.Ordinal).ToList();
        var downloaded=await Task.WhenAll(feeds.Select(async source=>
        {
            bool failed=false,observed=false;
            var rows=await WithBudgetAsync(source.Url,
                ()=>FetchOneAsync(source,maxPerFeed,cancellationToken,reuseWithin,name=>
                {failed=true;failures.Enqueue(name);},()=>observed=true),cancellationToken).ConfigureAwait(false);
            return (Rows:rows,Failed:failed,Observed:observed);
        })).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var now=clock.GetUtcNow();
        var perFeed=downloaded.Select(x=>FilterAndOrder(x.Rows,maxAgeHours,false,now)).ToArray();
        var validated=perFeed.Where((_,i)=>!downloaded[i].Failed).ToArray();
        var fail=failures.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var items=FoldFeeds(perFeed,maxPerFeed,maxAgeHours,newestFirst,now);
        var validatedItems=validated.Length==perFeed.Length?items:
            FoldFeeds(validated,maxPerFeed,maxAgeHours,newestFirst,now);
        var reports=validated.SelectMany(x=>x).DistinctBy(StoryGrouping.ReportId,StringComparer.Ordinal).ToArray();
        var observed=perFeed.Where((_,i)=>downloaded[i].Observed&&!downloaded[i].Failed).ToArray();
        var observedReports=observed.SelectMany(x=>x).DistinctBy(StoryGrouping.ReportId,StringComparer.Ordinal).ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        lock(failLock)failedFeeds=fail.ToList();
        return new RssRefreshSnapshot(items,validatedItems,reports,fail,feeds.Count,validated.Length)
            {ObservedCount=observed.Length,ObservedReports=observedReports};
    }

    private static IReadOnlyList<NewsItem> FoldFeeds(IReadOnlyList<NewsItem>[] perFeed,int maxPerFeed,int maxAgeHours,
        bool newestFirst,DateTimeOffset now)
    {
        // Round-robin, so every source is visible in the ticker instead of the busiest one winning.
        var result = new List<NewsItem>();
        var seenUrls = new HashSet<string>(StringComparer.Ordinal);
        var seenWords = new List<(HashSet<string> Words, int Index)>();
        var titleIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        // The publishers whose copy of a story was folded into the kept one: the urgent-news engine counts them as confirmations.
        var folded = new Dictionary<int, List<StoryReport>>();
        void Fold(int index, NewsItem copy)
        {
            if (copy.PublishedAt == DateTimeOffset.MinValue) return;
            var host = Uri.TryCreate(copy.Url, UriKind.Absolute, out var u) ? u.Host : "";
            if (!folded.TryGetValue(index, out var list)) folded[index] = list = new List<StoryReport>();
            if (list.Count < 12) list.Add(new StoryReport(copy.Source, host, copy.PublishedAt));
        }
        // Keep round-robin ordering among dated stories, then among undated ones.
        // Undated duplicates cannot mask a report with a known publication time.
        var candidates = Enumerable.Range(0, Math.Max(0, maxPerFeed))
            .SelectMany(i => perFeed.Where(feed => i < feed.Count).Select(feed => feed[i]))
            .OrderBy(item => item.PublishedAt == DateTimeOffset.MinValue);
        foreach (var item in candidates)
        {
                var titleKey = NormalizeTitle(item.Title);
                if (!seenUrls.Add(CanonicalizeUrl(item.Url))) continue;
                // Different publishers frequently syndicate the same story with different URLs.
                if (titleKey.Length >= 18 && titleIndex.TryGetValue(titleKey, out var sameTitle))
                {
                    Fold(sameTitle, item);
                    continue;
                }
                // ...and with different wording: the same story from another source (round-robin keeps the first source's version).
                var words = HeadlineDedup.Words(item.Title);
                var match = seenWords.FirstOrDefault(w => HeadlineDedup.AreSameStory(w.Words, words));
                if (match.Words is not null)
                {
                    // An alias belongs to the retained story, never to the next vacant result index.
                    if (titleKey.Length >= 18) titleIndex[titleKey] = match.Index;
                    Fold(match.Index, item);
                    continue;
                }
                if (titleKey.Length >= 18) titleIndex[titleKey] = result.Count;
                seenWords.Add((words, result.Count));
                result.Add(item);
        }
        foreach (var (index, reports) in folded) result[index] = result[index] with { StoryReports = reports };
        return FilterAndOrder(result,maxAgeHours,newestFirst,now);
    }

    /// <summary>Applies the age limit and optional chronological ordering. Undated items are kept at the end.</summary>
    public static IReadOnlyList<NewsItem> FilterAndOrder(IEnumerable<NewsItem> items, int maxAgeHours,
        bool newestFirst, DateTimeOffset now)
    {
        var cutoff = now.AddHours(-Math.Clamp(maxAgeHours, 1, 720));
        var result = items.Where(item => item.PublishedAt == DateTimeOffset.MinValue || item.PublishedAt >= cutoff).ToList();
        result = newestFirst
            ? result.OrderByDescending(item => item.PublishedAt).ToList()
            : result.OrderBy(item => item.PublishedAt == DateTimeOffset.MinValue).ToList();
        return result;
    }

    private static string NormalizeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;
        var decoded = WebUtility.HtmlDecode(title);
        return Regex.Replace(decoded, @"[^\p{L}\p{N}]+", " ").Trim().ToLowerInvariant();
    }

    private static string CanonicalizeUrl(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return value?.Trim() ?? string.Empty;
        var builder = new UriBuilder(uri) { Fragment = string.Empty };
        var query = System.Web.HttpUtility.ParseQueryString(builder.Query);
        foreach (var key in query.AllKeys.Where(k => k is not null &&
                     (k.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) ||
                      k.Equals("fbclid", StringComparison.OrdinalIgnoreCase) ||
                      k.Equals("gclid", StringComparison.OrdinalIgnoreCase))).ToList()) query.Remove(key);
        builder.Query = query.ToString() ?? string.Empty;
        return builder.Uri.AbsoluteUri.TrimEnd('/');
    }

    /// <summary>Downloads one feed and says whether it works: number of stories and the newest one.</summary>
    public Task<FeedTestResult> TestAsync(string url, CancellationToken ct = default) =>
        WithBudgetAsync(url, () => TestCoreAsync(url, ct), ct);

    private async Task<FeedTestResult> TestCoreAsync(string url, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(requestDeadline);
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > MaxFeedBytes) return new FeedTestResult(false, 0, null, "feed too large");
            var bytes = await ReadBoundedAsync(await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false), MaxFeedBytes, deadline.Token).ConfigureAwait(false);
            Interlocked.Add(ref downloadedBytes, bytes.LongLength);
            var items = Parse(bytes, "", 50, clock.GetUtcNow());
            return items.Count == 0
                ? new FeedTestResult(false, 0, null, "no stories found")
                : new FeedTestResult(true, items.Count, items.Where(i => i.PublishedAt != DateTimeOffset.MinValue)
                    .Select(i => (DateTimeOffset?)i.PublishedAt).Max(), "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or XmlException or IOException or InvalidOperationException or UriFormatException or InvalidDataException or ArgumentException)
        {
            return new FeedTestResult(false, 0, null, ex.Message);
        }
    }

    private async Task<List<NewsItem>> FetchOneAsync(FeedSource source, int maxItems, CancellationToken ct, TimeSpan reuseWithin, Action<string> recordFailure,Action recordObservation)
    {
        var state = states.GetOrAdd(source.Url, _ => new FeedState());
        await state.RefreshGate.WaitAsync(ct).ConfigureAwait(false);
        try { return await RefreshOneAsync(state, source, maxItems, ct, reuseWithin, recordFailure,recordObservation).ConfigureAwait(false); }
        finally { state.RefreshGate.Release(); }
    }

    private async Task<List<NewsItem>> RefreshOneAsync(FeedState state, FeedSource source, int maxItems, CancellationToken ct, TimeSpan reuseWithin, Action<string> recordFailure,Action recordObservation)
    {
        List<NewsItem> Cached()
        {
            lock (state) return state.Items?.Take(maxItems).Select(i =>
                i.Source == source.Name ? i : i with { Source = source.Name }).ToList() ?? new();
        }
        ct.ThrowIfCancellationRequested();
        lock (state)
        {
            var now = clock.GetUtcNow();
            if (reuseWithin > TimeSpan.Zero && maxItems <= CachedItemsPerFeed && state.ConsecutiveFailures == 0 &&
                state.Items is not null && state.LastOk is { } ok && now >= ok && now - ok < reuseWithin)
                return Cached();
            if (state.CoolingDown(now))
            {
                if (state.ConsecutiveFailures > 0) recordFailure(source.Name);
                return Cached();
            }
        }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(requestDeadline);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, source.Url);
            // Conditional GET: an unchanged feed costs a few hundred bytes and no parsing.
            lock (state)
            {
                if (state.ETag is not null) request.Headers.TryAddWithoutValidation("If-None-Match", state.ETag);
                if (state.LastModified is not null) request.Headers.TryAddWithoutValidation("If-Modified-Since", state.LastModified);
            }
            using var response = await http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token)
                .ConfigureAwait(false);

            ct.ThrowIfCancellationRequested();
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                lock (state)
                {
                    if (state.Items is null) throw new InvalidDataException("304 without a cached feed");
                    state.MarkOk(clock.GetUtcNow());
                    recordObservation();
                    return Cached();
                }
            }
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                var retry = response.Headers.RetryAfter?.Delta;
                if (retry is null && response.Headers.RetryAfter?.Date is { } retryDate)
                    retry = retryDate - clock.GetUtcNow();
                state.MarkFailed(clock.GetUtcNow(), $"HTTP {(int)response.StatusCode}", retry);
                recordFailure(source.Name);
                return Cached();
            }
            response.EnsureSuccessStatusCode();

            if (response.Content.Headers.ContentLength is > MaxFeedBytes)
                throw new InvalidDataException("feed exceeds the 5 MB size limit");
            var bytes = await ReadBoundedAsync(await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false), MaxFeedBytes, deadline.Token).ConfigureAwait(false);
            Interlocked.Add(ref downloadedBytes, bytes.LongLength);

            var parsed = Parse(bytes, source.Name, Math.Max(maxItems, CachedItemsPerFeed), clock.GetUtcNow());
            ct.ThrowIfCancellationRequested();
            lock (state)
            {
                state.ETag = response.Headers.ETag?.ToString();
                state.LastModified = response.Content.Headers.LastModified?.ToString("R");
                state.Items = parsed;
                state.MarkOk(clock.GetUtcNow());
            }
            recordObservation();
            return parsed.Take(maxItems).ToList();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or XmlException or IOException or InvalidDataException or UriFormatException or ArgumentException or InvalidOperationException)
        {
            System.Diagnostics.Debug.WriteLine($"OpsisNewsCrawler: feed '{source.Name}' failed: {ex.Message}");
            recordFailure(source.Name);
            state.MarkFailed(clock.GetUtcNow(), ex.Message);
            // Preserve the last successful snapshot immediately, not only on the next
            // cooldown refresh. The existing final age filter still applies.
            return Cached();
        }
    }

    /// <summary>Streams at most the allowed byte count, even when servers use chunked encoding or lie about Content-Length.</summary>
    public static async Task<byte[]> ReadBoundedAsync(Stream stream, long maxBytes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (maxBytes < 1) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        using var buffer = new MemoryStream();
        var bytes = new byte[16 * 1024];
        while (true)
        {
            var n = await stream.ReadAsync(bytes.AsMemory(), ct).ConfigureAwait(false);
            if (n == 0) return buffer.ToArray();
            if (buffer.Length + n > maxBytes) throw new InvalidDataException($"feed exceeds the {maxBytes} byte size limit");
            buffer.Write(bytes, 0, n);
        }
    }

    public static List<NewsItem> Parse(byte[] xml, string sourceName, int maxItems) =>
        Parse(xml, sourceName, maxItems, DateTimeOffset.UtcNow);

    internal static List<NewsItem> Parse(byte[] xml, string sourceName, int maxItems, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(xml);
        if (xml.LongLength > MaxFeedBytes) throw new InvalidDataException("RSS payload exceeds the 5 MB limit");
        if (maxItems <= 0) return new List<NewsItem>();
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            CheckCharacters = false,
            MaxCharactersFromEntities = 1024,
            MaxCharactersInDocument = MaxFeedBytes * 3
        };

        XDocument doc;
        using (var stream = new MemoryStream(xml))
        using (var reader = XmlReader.Create(stream, settings))
        {
            doc = XDocument.Load(reader);
        }

        // A well-formed HTML/XML error page is not a successful empty feed.
        // Retain last good content when a provider returns such a page with HTTP 200.
        if (doc.Root?.Name.LocalName is not ("rss" or "feed" or "RDF"))
            throw new XmlException("Unrecognized RSS/Atom document root");
        var items = new List<NewsItem>();
        var entries = doc.Descendants().Where(e => e.Name.LocalName is "item" or "entry");
        foreach (var entry in entries)
        {
            var title = Clean(ChildValue(entry, "title"));
            var link = FindLink(entry);
            if (string.IsNullOrEmpty(title) || link is null) continue;

            if (title.Length > MaxTitleLength) title = title[..MaxTitleLength].TrimEnd() + "…";
            var date = NewsDatePolicy.Normalize(ParseDate(ChildValue(entry, "pubDate") ?? ChildValue(entry, "published")
                                 ?? ChildValue(entry, "updated") ?? ChildValue(entry, "date")), now);
            var summary = ExtractSummary(entry, title);
            var image = ExtractImage(entry);
            items.Add(new NewsItem(title, link, sourceName, date ?? DateTimeOffset.MinValue, summary, image));
        }

        // Stable sort: items without a date keep the order of the feed.
        return items.OrderByDescending(i => i.PublishedAt).Take(maxItems).ToList();
    }

    private static string? ExtractSummary(XElement entry, string title)
    {
        var html = ChildValue(entry, "description") ?? ChildValue(entry, "summary")
                   ?? ChildValue(entry, "encoded") ?? ChildValue(entry, "content");
        if (string.IsNullOrWhiteSpace(html)) return null;

        var text = Clean(Regex.Replace(html, "<[^>]+>", " "));
        // WordPress feeds append "The post X appeared first on Y."
        text = Regex.Replace(text, @"\s*The post .* appeared first on .*$", "", RegexOptions.IgnoreCase).Trim();
        if (text.Length == 0 || string.Equals(text, title, StringComparison.OrdinalIgnoreCase)) return null;
        return text.Length > MaxSummaryLength ? text[..MaxSummaryLength].TrimEnd() + "…" : text;
    }

    private static string? ExtractImage(XElement entry)
    {
        foreach (var e in entry.Descendants())
        {
            var name = e.Name.LocalName;
            if (name is not ("enclosure" or "thumbnail" or "content")) continue;
            var url = (string?)e.Attribute("url");
            if (string.IsNullOrWhiteSpace(url)) continue;

            var type = (string?)e.Attribute("type");
            var medium = (string?)e.Attribute("medium");
            var isImage = name == "thumbnail"
                          || medium == "image"
                          || (type is not null && type.StartsWith("image", StringComparison.OrdinalIgnoreCase))
                          || (type is null && LooksLikeImage(url));
            if (isImage && ValidUrl(url) is { } valid) return valid;
        }

        var html = ChildValue(entry, "encoded") ?? ChildValue(entry, "description")
                   ?? ChildValue(entry, "summary") ?? ChildValue(entry, "content");
        if (string.IsNullOrEmpty(html)) return null;
        var m = Regex.Match(html, "<img[^>]+src=[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase);
        return m.Success ? ValidUrl(WebUtility.HtmlDecode(m.Groups[1].Value)) : null;
    }

    private static bool LooksLikeImage(string url)
    {
        var path = url.Split('?', '#')[0];
        return path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
               || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
               || path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
               || path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)
               || path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ChildValue(XElement parent, string localName) =>
        parent.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value;

    private static string? FindLink(XElement entry)
    {
        foreach (var l in entry.Elements().Where(e => e.Name.LocalName == "link"))
        {
            var rel = (string?)l.Attribute("rel");
            if (rel is not null && rel != "alternate") continue;
            var candidate = (string?)l.Attribute("href");
            if (string.IsNullOrWhiteSpace(candidate)) candidate = l.Value;
            var url = ValidUrl(candidate);
            if (url is not null) return url;
        }
        return ValidUrl(ChildValue(entry, "guid"));
    }

    private static string? ValidUrl(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri.AbsoluteUri
            : null;
    }

    private static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        return Regex.Replace(WebUtility.HtmlDecode(text), @"\s+", " ").Trim();
    }

    private static DateTimeOffset? ParseDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        const DateTimeStyles styles = DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal;
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, styles, out var value)) return value;

        // Accept "+0300" style offsets that some Greek feeds use after an ISO-like date.
        var fixedText = Regex.Replace(text, @"\s*([+-]\d{2})(\d{2})$", " $1:$2");
        return DateTimeOffset.TryParse(fixedText, CultureInfo.InvariantCulture, styles, out value) ? value : null;
    }

    public void Dispose() => http.Dispose();
}
