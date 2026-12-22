using System.Text;
using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class RssNewsProviderTests
{
    [Fact]
    public void AthensOfficialFeedsAreOptionalPresetsNotDefaultSubscriptions()
    {
        var urls = new[] { AppConfig.AthensIssuerFeed, AppConfig.AthensCorporateActionsFeed, AppConfig.AthensFinancialDataFeed };
        foreach (var url in urls)
        {
            Assert.Single(AppConfig.PresetFeeds, f => f.Url == url);
            Assert.DoesNotContain(AppConfig.DefaultFeeds().Values.SelectMany(f => f), f => f.Url == url);
            Assert.True(NetGuard.IsPublicHttpUrl(url));
        }
    }

    [Fact]
    public void Parse_HandlesRssDatesAndHtmlEntities()
    {
        const string rss = """
            <rss version="2.0"><channel><item>
              <title>Markets &amp; economy</title>
              <link>https://example.com/story</link>
              <pubDate>Tue, 13 Oct 2026 10:00:00 +0000</pubDate>
              <description><![CDATA[<p>Summary &amp; details</p>]]></description>
            </item></channel></rss>
            """;
        var items = RssNewsProvider.Parse(Encoding.UTF8.GetBytes(rss), "Example", 10);
        var item = Assert.Single(items);
        Assert.Equal("Markets & economy", item.Title);
        Assert.Equal("https://example.com/story", item.Url);
        Assert.Equal("Example", item.Source);
        Assert.Contains("Summary", item.Summary);
    }


    [Fact]
    public void Parse_KeepsUndatedEntriesAndSortsDatedEntriesNewestFirst()
    {
        const string rss = """
            <rss><channel>
              <item><title>Old story</title><link>https://example.com/old</link><pubDate>Mon, 12 Oct 2026 10:00:00 +0000</pubDate></item>
              <item><title>New story</title><link>https://example.com/new</link><pubDate>Thu, 15 Oct 2026 10:00:00 +0000</pubDate></item>
              <item><title>Undated story</title><link>https://example.com/undated</link></item>
            </channel></rss>
            """;
        var items = RssNewsProvider.Parse(Encoding.UTF8.GetBytes(rss), "Example", 10);
        Assert.Equal(3, items.Count);
        Assert.Equal("New story", items[0].Title);
        Assert.Contains(items, item => item.Title == "Undated story" && item.PublishedAt == DateTimeOffset.MinValue);
    }


    [Fact]
    public void FilterAndOrder_DropsOldDatedStoriesButKeepsUndatedAndNewestFirst()
    {
        var now = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);
        var items = new[]
        {
            new NewsItem("Old", "https://example.com/old", "A", now.AddDays(-10)),
            new NewsItem("Recent", "https://example.com/recent", "B", now.AddHours(-2)),
            new NewsItem("Undated", "https://example.com/undated", "C", DateTimeOffset.MinValue),
            new NewsItem("Newest", "https://example.com/newest", "D", now.AddMinutes(-5)),
        };

        var filtered = RssNewsProvider.FilterAndOrder(items, 24, newestFirst: true, now: now);

        Assert.Equal(new[] { "Newest", "Recent", "Undated" }, filtered.Select(item => item.Title));
    }

    [Fact]
    public async Task TestingAnUndatedFeedDoesNotReportYearOneAsNewestPublication()
    {
        using var provider = new RssNewsProvider(new CountingFeedHandler());
        var tested = await provider.TestAsync("https://example.com/feed");
        Assert.True(tested.Ok);
        Assert.Equal(1, tested.Count);
        Assert.Null(tested.Newest);
    }

    [Fact]
    public void Parse_IgnoresEntriesWithoutHttpLinks()
    {
        const string rss = "<rss><channel><item><title>Invalid</title><link>javascript:alert(1)</link></item></channel></rss>";
        Assert.Empty(RssNewsProvider.Parse(Encoding.UTF8.GetBytes(rss), "Example", 10));
    }

    [Fact]
    public async Task SharedFeedAcrossCategoriesReusesDownloadButKeepsEachSourceLabel()
    {
        var handler = new CountingFeedHandler();
        using var provider = new RssNewsProvider(handler);
        var url = "https://example.com/feed";
        var first = await provider.FetchAsync(new[] { new FeedSource("Category A", url) }, 8,
            CancellationToken.None, 168, false, TimeSpan.FromSeconds(30));
        var second = await provider.FetchAsync(new[] { new FeedSource("Category B", url) }, 8,
            CancellationToken.None, 168, false, TimeSpan.FromSeconds(30));
        Assert.Equal(1, handler.Calls);
        Assert.Equal("Category A", Assert.Single(first).Source);
        Assert.Equal("Category B", Assert.Single(second).Source);
        Assert.Single(provider.Health());
    }

    [Fact]
    public async Task ParallelRefreshesAndManualTestsShareHostBudget()
    {
        var handler = new SlowFeedHandler();
        using var provider = new RssNewsProvider(handler);
        var tasks = Enumerable.Range(0, 12).Select(i => (Task)provider.FetchAsync(
            new[] { new FeedSource("feed" + i, "https://example.com/feed" + i) }, 3))
            .Concat(Enumerable.Range(0, 6).Select(i => (Task)provider.TestAsync("https://example.com/test" + i)));
        await Task.WhenAll(tasks);
        Assert.InRange(provider.PeakConcurrentRequests, 1, RssNewsProvider.MaxConcurrentPerHost);
        Assert.Equal(18, handler.Calls);
    }

    [Fact]
    public async Task ConcurrentCategoryRefreshesReuseSameInFlightFeed()
    {
        var handler=new SlowFeedHandler();
        using var provider=new RssNewsProvider(handler);
        var url="https://example.com/feed";
        var first=provider.FetchAsync(new[]{new FeedSource("A",url)},3,CancellationToken.None,168,false,TimeSpan.FromSeconds(30));
        var second=provider.FetchAsync(new[]{new FeedSource("B",url)},3,CancellationToken.None,168,false,TimeSpan.FromSeconds(30));
        await Task.WhenAll(first,second);
        Assert.Equal(1,handler.Calls);
        Assert.Equal("A",Assert.Single(await first).Source);
        Assert.Equal("B",Assert.Single(await second).Source);
    }

    [Fact]
    public async Task CancellationWhileWaitingForFeedDoesNotPoisonHealthOrBudget()
    {
        var handler=new BlockingOnceHandler();
        using var provider=new RssNewsProvider(handler);
        var source=new[]{new FeedSource("A","https://example.com/feed")};
        var first=provider.FetchAsync(source,3);
        await handler.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var cancel=new CancellationTokenSource();
        var waiting=provider.FetchAsync(source,3,cancel.Token);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async()=>{await waiting;});
        handler.Release.TrySetResult(true);
        Assert.Single(await first);
        Assert.Single(await provider.FetchAsync(source,3));
        Assert.Equal(2,handler.Calls);
        Assert.Equal(0,Assert.Single(provider.Health()).ConsecutiveFailures);
    }

    private sealed class BlockingOnceHandler : HttpMessageHandler
    {
        public int Calls;
        public TaskCompletionSource<bool> Entered=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Release=new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            if(Interlocked.Increment(ref Calls)==1)
            {Entered.TrySetResult(true);await Release.Task.WaitAsync(ct);}
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {Content=new StringContent("<rss><channel><item><title>A headline</title><link>https://example.com/story</link></item></channel></rss>")};
        }
    }

    private sealed class SlowFeedHandler : HttpMessageHandler
    {
        public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            await Task.Delay(20, cancellationToken);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("<rss><channel><item><title>A headline</title><link>https://example.com/story</link></item></channel></rss>")
            };
        }
    }

    private sealed class CountingFeedHandler : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("<rss><channel><item><title>A shared headline</title><link>https://example.com/story</link></item></channel></rss>")
            });
        }
    }
}
