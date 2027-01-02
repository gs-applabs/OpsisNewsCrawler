using System.Net;
using System.Text;
using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

/// <summary>0.29.0 source quality (N31, N34, N36, N40): checked against the existing RSS engine with a scripted server.</summary>
public sealed class FeedEngine029Tests
{
    private sealed class Script : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> next;
        public List<HttpRequestMessage> Seen { get; } = new();
        public Script(Func<HttpRequestMessage, HttpResponseMessage> next) => this.next = next;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add(request);
            return Task.FromResult(next(request));
        }
    }

    private static string Rss(DateTimeOffset published) =>
        "<?xml version=\"1.0\"?><rss version=\"2.0\"><channel><title>T</title><item><title>A headline about something real</title>" +
        "<link>https://news.example/a</link><pubDate>" + published.ToString("R") + "</pubDate></item></channel></rss>";

    private static HttpResponseMessage Ok(string body, string? etag = null)
    {
        var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/rss+xml") };
        if (etag is not null) r.Headers.TryAddWithoutValidation("ETag", etag);
        return r;
    }

    // ---- N31 ----
    [Theory]
    [InlineData("this is not xml at all")]
    [InlineData("<rss><channel><item><title>no link</title></item></channel></rss>")]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY a \"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\">]><rss><channel><item><title>&a;&a;&a;</title></item></channel></rss>")]
    public async Task TestOfAMalformedFeedReportsAFailureAndNeverThrows(string body)
    {
        using var handler = new Script(_ => Ok(body));
        using var provider = new RssNewsProvider(handler);
        var result = await provider.TestAsync("https://bad.example/rss");
        Assert.False(result.Ok);
    }

    [Fact]
    public async Task HtmlSuccessDoesNotReplaceLastGoodFeedOrConditionalValidator()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        int phase = 0;
        using var handler = new Script(_ => phase == 0 ? Ok(Rss(clock.GetUtcNow().AddHours(-1)), "\"valid\"")
            : phase == 1 ? Ok("<html><body>Temporary gateway error</body></html>", "\"invalid\"")
            : new HttpResponseMessage(HttpStatusCode.NotModified));
        using var provider = new RssNewsProvider(handler, null, clock);
        var feed = new FeedSource("Source", "https://news.example/rss");
        Assert.Single(await provider.FetchAsync(new[] { feed }, 5));
        phase = 1;
        Assert.Single(await provider.FetchAsync(new[] { feed }, 5));
        Assert.Contains("Source", provider.LastFailedFeeds);
        Assert.Equal(1, Assert.Single(provider.Health()).ConsecutiveFailures);
        phase = 2;
        clock.Advance(TimeSpan.FromSeconds(31));
        Assert.Single(await provider.FetchAsync(new[] { feed }, 5));
        Assert.Contains(handler.Seen[2].Headers.IfNoneMatch, tag => tag.Tag == "\"valid\"");
        Assert.Equal(0, Assert.Single(provider.Health()).ConsecutiveFailures);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OldOrUndatedDuplicateCannotHideRecentArticle(bool undated)
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        using var handler = new Script(req => req.RequestUri!.Host.StartsWith("old")
            ? Ok(undated ? Rss(clock.GetUtcNow()).Replace("<pubDate>" + clock.GetUtcNow().ToString("R") + "</pubDate>", "")
                : Rss(clock.GetUtcNow().AddDays(-10)))
            : Ok(Rss(clock.GetUtcNow().AddHours(-1))));
        using var provider = new RssNewsProvider(handler, null, clock);
        var feeds = new[] { new FeedSource("Old", "https://old.example/rss"), new FeedSource("New", "https://new.example/rss") };
        var item = Assert.Single(await provider.FetchAsync(feeds, 5, maxAgeHours: 24));
        Assert.Equal("New", item.Source);
        Assert.Equal(clock.GetUtcNow().AddHours(-1).ToUnixTimeSeconds(), item.PublishedAt.ToUnixTimeSeconds());
    }

    // ---- N36 ----
    [Fact]
    public async Task ConditionalRequestsAreSentAndA304KeepsTheStoriesWithoutParsing()
    {
        var now = DateTimeOffset.UtcNow;
        using var handler = new Script(r => r.Headers.IfNoneMatch.Any(t => t.Tag == "\"v1\"")
            ? new HttpResponseMessage(HttpStatusCode.NotModified)
            : Ok(Rss(now.AddHours(-1)), "\"v1\""));
        using var provider = new RssNewsProvider(handler);
        var feed = new FeedSource("Cond", "https://cond.example/rss");
        var first = await provider.FetchAsync(new[] { feed }, 5);
        Assert.Single(first);
        // the second request is sent with If-None-Match and answered with 304: the stories stay
        var health = provider.Health().Single();
        Assert.Equal(0, health.ConsecutiveFailures);
        var second = await provider.FetchAsync(new[] { feed }, 5);
        Assert.Single(second);
        Assert.Equal(2, handler.Seen.Count);
        Assert.Contains(handler.Seen[1].Headers.IfNoneMatch, t => t.Tag == "\"v1\"");
    }

    // ---- N34 ----
    [Theory]
    [InlineData(1, false)]
    [InlineData(10, true)]
    [InlineData(40, true)]
    public void QuietSourcesAreAskedLessOftenButNeverForLong(int ageDays, bool delayed)
    {
        var now = DateTimeOffset.UtcNow;
        var delay = FeedRetryPolicy.QuietDelay(now.AddDays(-ageDays), now);
        Assert.Equal(delayed, delay is not null);
        if (delay is { } d) Assert.InRange(d, TimeSpan.FromMinutes(15), TimeSpan.FromHours(1));
        Assert.Null(FeedRetryPolicy.QuietDelay(null, now));
        Assert.Null(FeedRetryPolicy.QuietDelay(DateTimeOffset.MinValue, now));
        Assert.Null(FeedRetryPolicy.QuietDelay(now.AddDays(5), now));   // a date in the future proves nothing
    }

    [Fact]
    public async Task ASilentSourceIsNotFetchedAgainRightAwayButServesItsStories()
    {
        using var handler = new Script(_ => Ok(Rss(DateTimeOffset.UtcNow.AddDays(-25))));
        using var provider = new RssNewsProvider(handler);
        var feed = new FeedSource("Old", "https://old.example/rss");
        await provider.FetchAsync(new[] { feed }, 5, maxAgeHours: 720);
        var again = await provider.FetchAsync(new[] { feed }, 5, maxAgeHours: 720);
        Assert.Single(handler.Seen);              // the second call served the cached story
        Assert.Single(again);
        var health = provider.Health().Single();
        Assert.NotNull(health.NextRetryAt);
    }

    // ---- N40 ----
    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset current = now;
        public override DateTimeOffset GetUtcNow() => current;
        public void Advance(TimeSpan delta) => current += delta;
    }

    [Theory]
    [InlineData(429)]
    [InlineData(503)]
    [InlineData(500)]
    public async Task FailedRefreshKeepsLastSnapshotAndSameProviderRecovers(int status)
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        int phase = 0;
        using var handler = new Script(_ => phase == 1
            ? new HttpResponseMessage((HttpStatusCode)status)
            : Ok(Rss(clock.GetUtcNow().AddHours(-1)), phase == 0 ? "\"v1\"" : "\"v2\""));
        using var provider = new RssNewsProvider(handler, null, clock);
        var feed = new FeedSource("Flaky", "https://flaky.example/rss");
        Assert.Single(await provider.FetchAsync(new[] { feed }, 5));
        var lastOk = provider.Health().Single().LastOk;
        phase = 1;
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(await provider.FetchAsync(new[] { feed }, 5));
        var failed = Assert.Single(provider.Health());
        Assert.Equal(lastOk, failed.LastOk);
        Assert.Equal(1, failed.ConsecutiveFailures);
        Assert.Contains("Flaky", provider.LastFailedFeeds);
        Assert.Single(await provider.FetchAsync(new[] { feed }, 5));
        Assert.Equal(2, handler.Seen.Count);
        Assert.Empty(await provider.FetchAsync(new[] { feed }, 5, maxAgeHours: 1));
        Assert.Equal(2, handler.Seen.Count);
        clock.Advance(TimeSpan.FromSeconds(31));
        phase = 2;
        Assert.Single(await provider.FetchAsync(new[] { feed }, 5));
        Assert.Equal(3, handler.Seen.Count);
        var recovered = Assert.Single(provider.Health());
        Assert.Equal(0, recovered.ConsecutiveFailures);
        Assert.Equal(clock.GetUtcNow(), recovered.LastOk);
        Assert.Empty(provider.LastFailedFeeds);
    }

    [Fact]
    public async Task UndatedFeedDoesNotGetQuietSourceBackoff()
    {
        using var handler = new Script(_ => Ok("<rss><channel><item><title>Undated</title><link>https://news.example/a</link></item></channel></rss>"));
        using var provider = new RssNewsProvider(handler);
        var feed = new FeedSource("Unknown dates", "https://news.example/rss");
        Assert.Single(await provider.FetchAsync(new[] { feed }, 5));
        Assert.Null(Assert.Single(provider.Health()).NextRetryAt);
        Assert.Single(await provider.FetchAsync(new[] { feed }, 5));
        Assert.Equal(2, handler.Seen.Count);
    }

    [Fact]
    public async Task SnapshotKeepsFailedRowsForDisplayButNotValidatedReportsOrConfirmations()
    {
        var clock=new ManualClock(DateTimeOffset.UtcNow);
        int phase=0;
        using var handler=new Script(req=>
        {
            bool a=req.RequestUri!.Host.StartsWith("a.");
            if(a&&phase==1)return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            var xml=Rss(clock.GetUtcNow().AddMinutes(-5)).Replace("https://news.example/a",
                a?"https://a.example/report":"https://b.example/report");
            return Ok(xml);
        });
        using var provider=new RssNewsProvider(handler,null,clock);
        var feeds=new[]{new FeedSource("A","https://a.example/rss"),new FeedSource("B","https://b.example/rss")};
        var first=await provider.FetchSnapshotAsync(feeds,5);
        Assert.Equal(2,first.ValidatedReports.Count);
        Assert.Single(first.Items);
        phase=1;clock.Advance(TimeSpan.FromMinutes(1));
        var mixed=await provider.FetchSnapshotAsync(feeds,5);
        Assert.Equal(2,mixed.RequestedCount);Assert.Equal(1,mixed.ValidatedCount);
        Assert.Equal("A",Assert.Single(mixed.FailedFeeds));
        Assert.Single(mixed.Items);
        Assert.Equal("B",Assert.Single(mixed.ValidatedItems).Source);
        Assert.Equal("B",Assert.Single(mixed.ValidatedReports).Source);
        Assert.True(Assert.Single(mixed.ValidatedItems).StoryReports is not {Count:>0});
    }

    [Fact]
    public async Task FreshHttpObservationDiffersFromHealthyCacheReuseAndKeepsReportIdentity()
    {
        var clock=new ManualClock(DateTimeOffset.UtcNow);
        int phase=0;
        using var handler=new Script(_=>
        {
            if(phase==1)return new HttpResponseMessage(HttpStatusCode.NotModified);
            var xml=Rss(clock.GetUtcNow().AddMinutes(-5)).Replace("</channel>",
                "<item><title>Distinct article</title><link>https://news.example/A</link><pubDate>"+
                clock.GetUtcNow().ToString("R")+"</pubDate></item></channel>");
            return Ok(xml);
        });
        using var provider=new RssNewsProvider(handler,null,clock);
        var feeds=new[]{new FeedSource("Source","https://news.example/rss")};
        var fresh=await provider.FetchSnapshotAsync(feeds,5,reuseWithin:TimeSpan.FromSeconds(30));
        Assert.Equal(1,fresh.ObservedCount);Assert.Equal(2,fresh.ObservedReports.Count);
        Assert.Equal(2,fresh.ValidatedReports.Count);
        clock.Advance(TimeSpan.FromSeconds(5));
        var reused=await provider.FetchSnapshotAsync(feeds,5,reuseWithin:TimeSpan.FromSeconds(30));
        Assert.Equal(1,reused.ValidatedCount);Assert.Equal(2,reused.ValidatedReports.Count);
        Assert.Equal(0,reused.ObservedCount);Assert.Empty(reused.ObservedReports);Assert.Single(handler.Seen);
        phase=1;clock.Advance(TimeSpan.FromSeconds(31));
        var unchanged=await provider.FetchSnapshotAsync(feeds,5,reuseWithin:TimeSpan.FromSeconds(30));
        Assert.Equal(1,unchanged.ObservedCount);Assert.Equal(2,unchanged.ObservedReports.Count);
        Assert.Equal(2,handler.Seen.Count);
    }

    [Fact]
    public async Task AllFailedSnapshotCannotContributeNewEvidenceAndRecoveryRevalidates()
    {
        var clock=new ManualClock(DateTimeOffset.UtcNow);
        bool fail=false;
        using var handler=new Script(_=>fail
            ?new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            :Ok(Rss(clock.GetUtcNow().AddMinutes(-5))));
        using var provider=new RssNewsProvider(handler,null,clock);
        var feeds=new[]{new FeedSource("Source","https://news.example/rss")};
        var good=await provider.FetchSnapshotAsync(feeds,5);
        Assert.Single(good.ValidatedReports);
        fail=true;clock.Advance(TimeSpan.FromMinutes(1));
        var retained=await provider.FetchSnapshotAsync(feeds,5);
        Assert.Single(retained.Items);
        Assert.Equal(0,retained.ValidatedCount);
        Assert.Empty(retained.ValidatedItems);
        Assert.Empty(retained.ValidatedReports);
        Assert.Single(retained.FailedFeeds);
        var cooling=await provider.FetchSnapshotAsync(feeds,5);
        Assert.Empty(cooling.ValidatedReports);
        Assert.Equal(2,handler.Seen.Count);
        fail=false;clock.Advance(TimeSpan.FromMinutes(2));
        var recovered=await provider.FetchSnapshotAsync(feeds,5);
        Assert.Equal(1,recovered.ValidatedCount);
        Assert.Single(recovered.ValidatedReports);
        Assert.Empty(recovered.FailedFeeds);
    }

}

public sealed class ReadStoreLimitTests
{
    [Fact]
    public void BatchAcknowledgementPersistsAllLinksImmediately()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "read.json");
            var store = new ReadStore(path);
            store.MarkReadMany(new string?[] { null, " ", "https://example.org/a", "https://example.org/b", "https://EXAMPLE.org/a" });
            Assert.Equal(2, store.Count);
            var reloaded = new ReadStore(path);
            Assert.True(reloaded.IsRead("https://example.org/a"));
            Assert.True(reloaded.IsRead("https://example.org/b"));
            Assert.Equal(2, reloaded.Count);
            var saved = File.ReadAllText(path);
            store.MarkReadMany(Array.Empty<string>());
            Assert.Equal(saved, File.ReadAllText(path));
        }
        finally { Directory.Delete(dir, true); }
    }


    [Fact]
    public void AcknowledgementsKeepCaseSensitiveArticlePathsAndSeparateAlertNamespaces()
    {
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path=Path.Combine(dir,"read.json");
            var store=new ReadStore(path);
            store.MarkReadMany(new[]{"https://example.org/A?q=X","breaking:https://example.org/a","topic-alert:ABC"});
            Assert.True(store.IsRead("https://EXAMPLE.org/A?q=X#section"));
            Assert.False(store.IsRead("https://example.org/a?q=X"));
            Assert.False(store.IsRead("https://example.org/A?q=x"));
            Assert.False(store.IsRead("https://example.org/a"));
            Assert.True(store.IsRead("breaking:https://EXAMPLE.org/a#section"));
            Assert.False(store.IsRead("breaking:https://example.org/A"));
            Assert.True(store.IsRead("topic-alert:abc"));
            var reloaded=new ReadStore(path);
            Assert.Equal(3,reloaded.Count);
            Assert.True(reloaded.IsRead("https://example.org/A?q=X"));
            Assert.False(reloaded.IsRead("https://example.org/a?q=X"));
        }
        finally{Directory.Delete(dir,true);}
    }

    [Fact]
    public void ReadListNeverGrowsPastItsLimit_N38()
    {
        var path = Path.Combine(Path.GetTempPath(), "opsis-read-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var many = Enumerable.Range(0, ReadStore.MaxEntries + 200).ToDictionary(i => "https://n.example/" + i, i => DateTimeOffset.UtcNow.AddMinutes(-i));
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(many));
            var store = new ReadStore(path);
            Assert.True(store.Count <= ReadStore.MaxEntries);
            store.MarkRead("https://n.example/new");
            Assert.True(store.Count <= ReadStore.MaxEntries);
            Assert.True(store.IsRead("https://n.example/new"));
            Assert.True(store.IsRead("https://n.example/0"));                          // the newest stay
            Assert.False(store.IsRead("https://n.example/" + (ReadStore.MaxEntries + 199)));   // the oldest go
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }


}
