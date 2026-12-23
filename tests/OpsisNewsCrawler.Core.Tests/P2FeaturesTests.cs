using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;
public sealed class P2FeaturesTests
{
    private static readonly DateTimeOffset Day = new(2026,11,23,12,0,0,TimeSpan.Zero);
    [Fact] public void TopicWatchFindsKeywordsWithLocalRegionBoost()
    {
        var item = new NewsItem("Earthquake in Athens", "https://example.org/a","Source",Day);
        var topic = new TopicWatch { Name="Seismic",Terms=new(){"earthquake"},Region="Athens" };
        Assert.Equal(35,Assert.Single(TopicMatcher.Find(new[]{item},new[]{topic})).Score);
    }
    [Fact] public void StoryExplorerClustersSimilarTitlesButNotDistantEvents()
    {
        var items = new[] {
            new NewsItem("Markets in Europe rebound after Thursday session","https://example.org/a","A",Day),
            new NewsItem("Markets in Europe rebound after Thursday session","https://example.net/b","B",Day.AddMinutes(-5)),
            new NewsItem("Markets in Europe rebound after Thursday session","https://example.com/c","C",Day.AddDays(-3))
        };
        var g=StoryExplorer.Cluster(items);
        Assert.Equal(2,g.Count); Assert.Equal(2,g[0].Reports.Count);
        Assert.Equal(2,g[0].PublisherGroups);
    }
    [Fact] public void ManualStorySplitMergeAndResetPersistWithoutChangingNews()
    {
        var items = new[] {
            new NewsItem("Markets in Europe rebound after Thursday session","https://example.org/a","A",Day),
            new NewsItem("Markets in Europe rebound after Thursday session","https://example.net/b","B",Day.AddMinutes(-5)),
            new NewsItem("A distinct event across the ocean","https://example.com/c","C",Day.AddMinutes(-10))
        };
        var original=StoryExplorer.Cluster(items);
        var pair=Assert.Single(original.Where(g=>g.Reports.Count==2));
        var empty=new Dictionary<string,string>();
        Assert.False(StoryGrouping.TrySplit(empty,pair,pair.Reports,out _));
        Assert.True(StoryGrouping.TrySplit(empty,pair,new[]{items[1]},out var split));
        var separated=StoryExplorer.Cluster(items,null,split);
        Assert.Equal(3,separated.Count);
        Assert.Equal(2,separated.Count(g=>g.ManualGroupId is not null));
        var selected=separated.Where(g=>g.Reports.Contains(items[1])||g.Reports.Contains(items[2])).ToArray();
        Assert.True(StoryGrouping.TryMerge(split,selected,out var merged));
        var joined=StoryExplorer.Cluster(items,null,merged);
        Assert.Equal(2,joined.Count);
        var manual=Assert.Single(joined.Where(g=>g.Reports.Count==2));
        Assert.Contains(items[1],manual.Reports);
        Assert.Contains(items[2],manual.Reports);
        // A partial search result must not orphan unseen reports when a manual group is merged.
        var filtered=StoryExplorer.Cluster(new[]{items[0],items[1]},null,merged);
        Assert.True(StoryGrouping.TryMerge(merged,filtered,out var all));
        var whole=Assert.Single(StoryExplorer.Cluster(items,null,all));
        Assert.Equal(3,whole.Reports.Count);
        var dir=Path.Combine(Path.GetTempPath(),"story-group-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path=Path.Combine(dir,"config.json");
            var config=new AppConfig {StoryGroupAssignments=all};
            Assert.True(config.TrySave(path));
            var restored=AppConfig.ReadForImport(path).StoryGroupAssignments;
            Assert.Equal(3,restored.Count);
            var reloaded=Assert.Single(StoryExplorer.Cluster(items,null,restored));
            Assert.Equal(whole.ManualGroupId,reloaded.ManualGroupId);
            Assert.Empty(StoryGrouping.Reset(restored,new[]{reloaded}));
            Assert.Equal(2,StoryExplorer.Cluster(items).Count);
        }
        finally {Directory.Delete(dir,true);}
    }

    [Fact] public void UndatedReportsStaySeparateAndUrlPathCaseIsNotFolded()
    {
        var a=new NewsItem("Markets in Europe rebound after Thursday session","https://example.org/News","A",DateTimeOffset.MinValue);
        var b=a with {Url="https://example.org/news"};
        Assert.NotEqual(StoryGrouping.ReportId(a),StoryGrouping.ReportId(b));
        Assert.Equal(StoryGrouping.ReportId(a),StoryGrouping.ReportId(a with {Url="https://EXAMPLE.org/News#section"}));
        Assert.Equal(2,StoryExplorer.Cluster(new[]{a,b}).Count);
        Assert.Single(StoryExplorer.Cluster(new[]{a,a}));
        var datedA=a with {PublishedAt=Day};
        var datedB=b with {PublishedAt=Day.AddMinutes(-1)};
        var group=Assert.Single(StoryExplorer.Cluster(new[]{datedA,datedB}));
        Assert.Equal(2,StoryAnalysis.Timeline(group).Count);
        Assert.Equal(2,FactCheckSupport.Review(group).Links.Count);
        Assert.Empty(StoryGrouping.Normalize(new Dictionary<string,string>{{"invalid","invalid"}}));
    }

    [Fact] public void DigestEncodesHtmlAndNeverIncludesJavascriptUrls()
    {
        var news = new NewsItem("<script>alert(1)</script>","javascript:alert(2)","A",Day,"<img src=x>");
        var html=NewsDigest.Html(new[]{news},new DateOnly(2026,11,23),"Daily");
        Assert.DoesNotContain("<script>",html);
        Assert.DoesNotContain("javascript:alert",html);
        Assert.Contains("&lt;img",html);
    }
    [Fact] public void TimelinePreservesAncientYearWithoutChangingTimestamp()
    {
        var e = new TimelineEvent("490","Battle","Calendar",Day,-490,"chronikologio",null);
        var line=Assert.Single(SuiteTimeline.Build(Array.Empty<NewsItem>(),new[]{e}));
        Assert.Equal(-490,line.HistoricalYear);
        Assert.Equal(Day,line.At);
    }
    [Fact] public void TimelineFiltersBeforeLimitingAndPreservesDistinctSources()
    {
        var events = new[] { new TimelineEvent("x","Same","Calendar",Day,-490,"A",null),
            new TimelineEvent("x","Same","Calendar",Day,-490,"B",null),
            new TimelineEvent("y","Weather","Weather",Day.AddHours(1),null,"C",null),
            new TimelineEvent("old","Old","Calendar",Day.AddDays(-2),null,"A",null) };
        var rows=SuiteTimeline.Build(Array.Empty<NewsItem>(),events,500,"Calendar",Day.AddDays(-1));
        Assert.Equal(2,rows.Count);
        Assert.All(rows,row=>Assert.Equal(-490,row.HistoricalYear));
        Assert.Single(SuiteTimeline.Build(Array.Empty<NewsItem>(),events,1,"Calendar",Day.AddDays(-1)));
    }
    [Fact] public void LedgerComputesFeesAndRealizedWeightedCostAndSplit()
    {
        var entries=new[] {
            new PortfolioTransaction("ABC",Day,PortfolioAction.Buy,10,100,5),
            new PortfolioTransaction("ABC",Day.AddHours(1),PortfolioAction.Sell,4,120,2),
            new PortfolioTransaction("ABC",Day.AddHours(2),PortfolioAction.Split,2,0),
            new PortfolioTransaction("ABC",Day.AddHours(3),PortfolioAction.Dividend,1,20,1)
        };
        var p=PortfolioLedger.Calculate(entries);
        Assert.Equal(12,p.Units);
        Assert.Equal(603,p.CostBasis);
        Assert.Equal(76,p.RealizedPnl);
        Assert.Equal(19,p.Dividends);
        Assert.Equal(8,p.Fees);
    }
    [Fact] public void LedgerKeepsCurrenciesSeparateAndExposesAverageCost()
    {
        var buy=new PortfolioTransaction("ABC",Day,PortfolioAction.Buy,10,100,5,"eur");
        var p=PortfolioLedger.Calculate(new[]{buy});
        Assert.Equal(100.5m,p.AverageUnitCost);
        Assert.Throws<InvalidOperationException>(()=>PortfolioLedger.Calculate(new[]{buy,buy with {Currency="USD"}}));
    }
    [Fact] public void OversellingThrows() =>
        Assert.Throws<InvalidOperationException>(()=>PortfolioLedger.Calculate(new[]{
            new PortfolioTransaction("X",Day,PortfolioAction.Sell,1,1)}));
}
