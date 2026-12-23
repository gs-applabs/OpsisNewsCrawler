using System.Text.Json;
using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

/// <summary>0.29.0 news intelligence (N01-N10): extensions of the existing topic matcher and story explorer, pure and offline.</summary>
public sealed class NewsIntelligenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static NewsItem Item(string title, string host, DateTimeOffset at, string? summary = null, string? source = null) =>
        new(title, $"https://{host}/a/{Math.Abs(title.GetHashCode())}", source ?? host, at, summary);

    private static StoryCluster Cluster(params NewsItem[] reports) =>
        new(reports[0].Url, reports[0].Title, reports.Max(r => r.PublishedAt), reports, reports.Select(r => r.Source).Distinct().Count());

    // ---- N01 ----
    [Fact]
    public void OldSettingsGetUniqueStableTopicIdsAndKeepThem()
    {
        var json = "{\"TopicWatches\":[{\"Name\":\"A\",\"Terms\":[\"athens\"]},{\"Name\":\"B\",\"Terms\":[\"paris\"],\"Id\":\"dup-id-1\"},{\"Name\":\"C\",\"Terms\":[\"rome\"],\"Id\":\"dup-id-1\"}]}";
        var path = Path.Combine(Path.GetTempPath(), "opsis-cfg-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, json);
            var cfg = AppConfig.Load(path);
            var ids = cfg.TopicWatches.Select(t => t.Id).ToList();
            Assert.Equal(3, ids.Distinct().Count());
            Assert.All(ids, id => Assert.InRange(id.Length, 4, 32));
            Assert.Equal("dup-id-1", cfg.TopicWatches[1].Id);   // a valid unique id is kept
            Assert.True(cfg.TrySave(path));
            Assert.Equal(ids, AppConfig.Load(path).TopicWatches.Select(t => t.Id));   // stable across save and load
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void TopicFilterNarrowsBySourceScoreRegionAndId()
    {
        var a = new TopicWatch { Id = "topic-aaa", Name = "Quakes", Terms = new() { "earthquake" }, Region = "Athens" };
        var b = new TopicWatch { Id = "topic-bbb", Name = "Markets", Terms = new() { "stocks" } };
        var news = new[]
        {
            Item("Earthquake near Athens felt in the city", "one.example", Now.AddHours(-1), source: "One"),
            Item("Stocks rally after the session", "two.example", Now.AddHours(-2), source: "Two"),
            Item("Earthquake drill in Crete", "two.example", Now.AddDays(-3), source: "Two")
        };
        Assert.Equal(3, TopicMatcher.Find(news, new[] { a, b }).Count);
        Assert.Equal(2, TopicMatcher.Find(news, new[] { a, b }, new TopicFilter(TopicIds: new HashSet<string> { "topic-aaa" })).Count);
        Assert.Single(TopicMatcher.Find(news, new[] { a, b }, new TopicFilter(Source: "Two", Since: Now.AddDays(-1))));
        Assert.Single(TopicMatcher.Find(news, new[] { a, b }, new TopicFilter(Region: "athens", MinScore: 35)));
    }

    // ---- N02 ----
    [Fact]
    public void EmergingTopicNeedsSeveralPublishersAndAClearRise()
    {
        var items = new List<NewsItem>();
        for (var i = 0; i < 4; i++) items.Add(Item($"Wildfire spreads near the village number {i}", $"pub{i}.example", Now.AddHours(-1).AddMinutes(-i)));
        // a habitual word: in the baseline every day and now
        for (var i = 0; i < 30; i++) items.Add(Item($"Weather report for the region today {i}", $"pub{i % 5}.example", Now.AddHours(-10).AddMinutes(-i * 20)));
        for (var i = 0; i < 4; i++) items.Add(Item($"Weather report for the region now {i}", $"pub{i}.example", Now.AddMinutes(-30 - i)));
        var topics = EmergingTopics.Find(items, Now);
        Assert.Contains(topics, t => t.Term == "wildfire" && t.RecentPublishers >= 3);
        Assert.DoesNotContain(topics, t => t.Term == "weather");
        Assert.Empty(EmergingTopics.Find(items.Take(2), Now));   // too little to say anything
    }

    // ---- N03 ----
    [Fact]
    public void TimelineIsInPublicationOrderAndFoldsTheSameLink()
    {
        var first = Item("Bridge collapse reported in the north", "a.example", Now.AddHours(-3));
        var later = Item("Bridge collapse: rescue teams arrive", "b.example", Now.AddHours(-1));
        var undated = new NewsItem("Bridge collapse analysis", "https://c.example/x", "C", DateTimeOffset.MinValue);
        var timeline = StoryAnalysis.Timeline(Cluster(later, first, first, undated));
        Assert.Equal(new[] { "a.example", "b.example" }, timeline.Select(t => t.Source));
    }

    // ---- N04 ----
    [Fact]
    public void DifferingNumbersAreShownNotResolved()
    {
        var a = Item("Flood leaves 5 dead in the valley", "a.example", Now);
        var b = Item("Flood: 7 dead in the valley, officials say", "b.example", Now);
        var diff = Assert.Single(StoryAnalysis.Differences(Cluster(a, b)));
        Assert.Equal("number", diff.Kind);
        Assert.Equal(new[] { "5", "7" }, diff.Values);
        Assert.Equal(2, diff.Sources.Count);
        var same = Item("Flood leaves 5 dead in the valley region", "c.example", Now);
        Assert.Empty(StoryAnalysis.Differences(Cluster(a, same)));
        Assert.Empty(StoryAnalysis.Differences(Cluster(a)));   // one publisher: nothing to compare
    }

    // ---- N05 ----
    [Fact]
    public void AgencyAttributionAndIdenticalTextAreCommonOrigin()
    {
        var a = Item("Minister resigns after talks (Reuters)", "a.example", Now);
        var b = Item("Minister resigns after talks - Reuters", "b.example", Now);
        var origin = Assert.Single(StoryAnalysis.CommonOrigins(Cluster(a, b)));
        Assert.Equal("Reuters", origin.Agency);
        Assert.Equal(2, origin.Reports.Count);

        var text = "The government confirmed on Thursday that the new tax package will be voted next week in parliament";
        var c = Item("Tax package to be voted", "c.example", Now, text);
        var d = Item("Tax package vote next week", "d.example", Now, text);
        var same = Assert.Single(StoryAnalysis.CommonOrigins(Cluster(c, d)));
        Assert.Null(same.Agency);
        Assert.Empty(StoryAnalysis.CommonOrigins(Cluster(a)));
    }

    // ---- N08 ----
    [Fact]
    public void GeoHintNeedsOneUnambiguousCountry()
    {
        var france = NewsGeo.Hint(Item("President of France visits the flood area", "a.example", Now));
        Assert.NotNull(france);
        Assert.Equal("FR", france!.CountryCode);
        Assert.Null(NewsGeo.Hint(Item("Talks between France and Germany continue", "a.example", Now)));   // two countries: unknown
        Assert.Null(NewsGeo.Hint(Item("Local council approves the new budget", "a.example", Now)));       // none: unknown
        Assert.Null(NewsGeo.Hint(Item("Georgia primary results", "a.example", Now)));                      // ambiguous name: unknown
    }

    // ---- N10 ----
    [Fact]
    public void SearchMatchesAllTermsIgnoringAccentsAndRanksTitleHitsFirst()
    {
        var news = new[]
        {
            Item("Σεισμός στην Κρήτη: τι λένε οι ειδικοί", "a.example", Now.AddHours(-5), source: "A"),
            Item("Ειδήσεις της ημέρας", "b.example", Now.AddHours(-1), "Μικρός σεισμός στην Κρήτη χθες", source: "B"),
            Item("Σεισμός στην Ιαπωνία", "c.example", Now, source: "C")
        };
        var result = NewsSearch.Find(news, new NewsQuery("σεισμος κρητη"));
        Assert.Equal(new[] { "A", "B" }, result.Select(r => r.Source));        // title hit first, then the summary hit
        Assert.Single(NewsSearch.Find(news, new NewsQuery("σεισμος", Source: "C")));
        Assert.Single(NewsSearch.Find(news, new NewsQuery("σεισμος", From: Now.AddMinutes(-30))));
        Assert.Equal(3, NewsSearch.Find(news, new NewsQuery()).Count);
        Assert.True(NewsSearch.Find(Enumerable.Range(0, 1000).Select(i => Item("Earthquake " + i, "x.example", Now)), new NewsQuery("earthquake")).Count <= NewsSearch.MaxResults);
    }
    [Fact]
    public void ArchiveSearchSnapshotTracksEditsAndClear()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var archive = new NewsArchive(Path.Combine(dir, "archive.json"));
            var now = DateTimeOffset.UtcNow;
            var first = new NewsItem("Σεισμός στην Κρήτη", "https://example.org/a", "A", now, "Νέα ενημέρωση");
            archive.Observe(new[] { first }, now);
            Assert.Single(archive.Search(new NewsQuery("σεισμος κρητη")));
            Assert.Single(archive.Search(new NewsQuery("ενημερωση")));
            archive.Observe(new[] { first with { Title = "Πυρκαγιά στην Κρήτη" } }, now.AddMinutes(1));
            Assert.Empty(archive.Search(new NewsQuery("σεισμος")));
            Assert.Single(archive.Search(new NewsQuery("πυρκαγια κρητη")));
            archive.Clear();
            Assert.Empty(archive.Search(new NewsQuery()));
        }
        finally { Directory.Delete(dir, true); }
    }


    [Fact]
    public void ArchivePreservesCaseSensitiveAddressesAndScopesObservedVersions()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "archive.json");
            var now = DateTimeOffset.UtcNow;
            var archive = new NewsArchive(path);
            var first = new NewsItem("Original headline", "https://EXAMPLE.org/Case?q=A#first", "A", now, "First summary");
            var other = first with { Url="https://example.org/case?q=A", Title="Different article" };
            var otherQuery = first with { Url="https://example.org/Case?q=a", Title="Different query" };
            archive.Observe(new[] { first, other, otherQuery }, now);
            Assert.Equal(3, archive.Count);
            Assert.Empty(archive.Changes);
            var revised = first with { Url="https://example.org/Case?q=A#second", Title="Revised headline" };
            archive.Observe(new[] { revised, first }, now.AddMinutes(1));
            Assert.Equal(3, archive.Count);
            var change = Assert.Single(archive.ChangesFor(first.Url));
            Assert.Equal("Original headline", change.OldTitle);
            Assert.Equal("Revised headline", change.NewTitle);
            Assert.Empty(archive.ChangesFor(other.Url));
            Assert.Empty(archive.ChangesFor(otherQuery.Url));
            Assert.Empty(archive.ChangesFor("http://localhost/Case?q=A"));
            archive.Flush(now.AddMinutes(2));
            var reloaded = new NewsArchive(path);
            Assert.Equal(3, reloaded.Count);
            Assert.Equal(change, Assert.Single(reloaded.ChangesFor(revised.Url)));
            Assert.Single(reloaded.Search(new NewsQuery("Revised headline")));
        }
        finally { Directory.Delete(dir,true); }
    }

    [Fact]
    public void NormalizedDuplicateTopicTermsCannotInflateRelevance()
    {
        var item = new NewsItem("Σεισμός στην Αθήνα", "https://example.org/a", "A", Now);
        var topic = new TopicWatch { Name="Test", Terms=new(){"σεισμός","ΣΕΙΣΜΟΣ","σεισμος","   σεισμός   "} };
        var match=Assert.Single(TopicMatcher.Find(new[]{item},new[]{topic}));
        Assert.Equal(20,match.Score);
        Assert.Equal("σεισμός",Assert.Single(match.MatchedTerms));
        Assert.False(match.RegionMatched);
        Assert.Empty(TopicMatcher.Find(new[]{item},new[]{topic},new TopicFilter(MinScore:40)));
    }

    [Fact]
    public void PersistentCalendarCancellationBlocksOldReplayAndSurvivesBackup()
    {
        var at=new DateTimeOffset(2026,12,23,12,0,0,TimeSpan.Zero);
        var entry=new EconomicEvent("bls-test","Release","US",at,"BLS"){Sequence=2};
        var cancellation=new EconomicScheduleUpdate(Array.Empty<EconomicEvent>(),new HashSet<string>{"bls-test"})
        {
            CancelledRevisions=new Dictionary<string,int>{{"bls-test",3}}
        };
        var cancelled=EconomicCalendar.ApplyPersistentUpdate(new[]{entry},null,cancellation);
        Assert.Empty(cancelled.Events);
        Assert.Equal(3,Assert.Single(cancelled.Cancellations).Revision);
        var backup=EconomicCalendar.ExportBackup(cancelled.Events,cancelled.Cancellations);
        var restored=EconomicCalendar.ApplyPersistentUpdate(Array.Empty<EconomicEvent>(),null,EconomicCalendar.ImportBackupOrEvents(backup));
        Assert.Equal(cancelled.Cancellations,restored.Cancellations);
        var replay=EconomicCalendar.ApplyPersistentUpdate(restored.Events,restored.Cancellations,
            EconomicCalendar.FromEvents(new[]{entry,entry with{Sequence=null},entry with{Sequence=3}}));
        Assert.Empty(replay.Events);
        var renewed=EconomicCalendar.ApplyPersistentUpdate(replay.Events,replay.Cancellations,
            EconomicCalendar.FromEvents(new[]{entry with{Sequence=4}}));
        Assert.Equal(4,Assert.Single(renewed.Events).Sequence);
        Assert.Equal(3,Assert.Single(renewed.Cancellations).Revision);
        var older=EconomicCalendar.ApplyPersistentUpdate(renewed.Events,renewed.Cancellations,cancellation);
        Assert.Equal(4,Assert.Single(older.Events).Sequence);
    }

    [Fact]
    public void ClassifiedCancellationOnlyIcsIsAValidUpdateAndOldJsonStillImports()
    {
        const string ics="BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:cancel-test\r\nSEQUENCE:2\r\nSTATUS:CANCELLED\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var update=EconomicCalendar.ImportClassifiedIcsUpdate(ics,"Local calendar","GR","macro");
        Assert.Empty(update.Events);
        var id=Assert.Single(update.CancelledIds);
        Assert.Equal(2,update.CancelledRevisions[id]);
        var old=new EconomicEvent("old","Event","GR",DateTimeOffset.UtcNow,"Local");
        var imported=EconomicCalendar.ImportBackupOrEvents(EconomicCalendar.ExportJson(new[]{old}));
        Assert.Equal(old,Assert.Single(imported.Events));
        Assert.Empty(imported.CancelledIds);
    }

    [Fact]
    public void SettingsRoundTripRetainsCancellationWatermarks()
    {
        var settings=new AppConfig
        {
            EconomicCancellations=new(){new("cancelled",2)},
            EconomicEvents=new(){new EconomicEvent("cancelled","Release","GR",DateTimeOffset.UtcNow,"Local"){Sequence=1}}
        };
        var json=System.Text.Json.JsonSerializer.Serialize(settings);
        var restored=System.Text.Json.JsonSerializer.Deserialize<AppConfig>(json)!;
        restored.Normalize();
        Assert.Empty(restored.EconomicEvents);
        Assert.Equal(new EconomicCancellation("cancelled",2),Assert.Single(restored.EconomicCancellations));
    }

    [Fact]
    public void TopicExplanationReportsOnlyMatchedTermsAndTextualRegion()
    {
        var item=new NewsItem("Σεισμός στην Αθήνα","https://example.org/a","A",Now,Summary:"Δονήσεις");
        var watch=new TopicWatch{Name="Earthquake",Terms=new(){"σεισμός","Λονδίνο","δονήσεις","ΣΕΙΣΜΟΣ"},Region="Αθήνα"};
        var match=Assert.Single(TopicMatcher.Find(new[]{item},new[]{watch}));
        Assert.Equal(55,match.Score);
        Assert.Equal(new[]{"σεισμός","δονήσεις"},match.MatchedTerms);
        Assert.True(match.RegionMatched);
    }

    [Fact]
    public void IndexedMarketComparisonUsesOnlyCommonRealDates()
    {
        var d=new DateOnly(2026,12,1);
        IReadOnlyList<DatedClose> a=new[]{new DatedClose(d,10),new DatedClose(d.AddDays(1),15),new DatedClose(d.AddDays(2),20)};
        IReadOnlyList<DatedClose> b=new[]{new DatedClose(d,100),new DatedClose(d.AddDays(2),90),new DatedClose(d.AddDays(3),110)};
        IReadOnlyList<DatedClose> c=new[]{new DatedClose(d,20),new DatedClose(d.AddDays(2),30)};
        var result=MarketMetrics.CompareAligned(new[]{("A","A",a),("B","B",b),("C","C",c)})!;
        Assert.Equal(new[]{d,d.AddDays(2)},result.Days);
        Assert.Equal(new[]{100d,200d},result.Lines[0].Values);
        Assert.Equal(new[]{100d,90d},result.Lines[1].Values);
        Assert.Equal(new[]{100d,150d},result.Lines[2].Values);
        Assert.Null(MarketMetrics.CompareAligned(new[]{("A","A",a),("B","B",b)},2));
        var conflicted=c.Append(new DatedClose(d.AddDays(2),31)).ToArray();
        Assert.Null(MarketMetrics.CompareAligned(new[]{("A","A",a),("B","B",(IReadOnlyList<DatedClose>)conflicted)}));
        Assert.Null(MarketMetrics.CompareAligned(Enumerable.Range(0,6).Select(i=>(i.ToString(),i.ToString(),a))));
    }

    private static MarketCorporateHistory CorporateFixture()
    {
        var d=new DateOnly(2020,1,6);
        return new MarketCorporateHistory
        {
            InstrumentKey="Athens|XATH|EXAMPLE",Label="Example",Currency="EUR",Source="Test fixture",
            PriceBasis="unadjusted",CompleteCorporateActions=true,CoverageStart=d,CoverageEnd=d.AddDays(2),
            Prices=new(){new(d,100),new(d.AddDays(1),50),new(d.AddDays(2),45)},
            Actions=new(){new(d.AddDays(1),2,0),new(d.AddDays(2),1,5)}
        };
    }

    [Fact]
    public void CorporateReturnCorrectsSplitAndGrossDividendWithoutChangingRawPrices()
    {
        var h=CorporateFixture();
        Assert.True(CorporateReturnHistory.IsValid(h));
        Assert.Equal(new[]{100m,100m,90m},CorporateReturnHistory.Indexed(h,false)!.Select(x=>x.Close));
        Assert.Equal(new[]{100m,100m,100m},CorporateReturnHistory.Indexed(h,true)!.Select(x=>x.Close));
        Assert.Equal(50m,h.Prices[1].Close);
        var sameDay=h with{Actions=new(){new(h.Prices[1].Day,2,1)}};
        Assert.Equal(102m,CorporateReturnHistory.Indexed(sameDay,true)![1].Close);
    }

    [Fact]
    public void CorporateReturnRejectsUnknownBasisMissingCoverageAndConflicts()
    {
        var h=CorporateFixture();
        Assert.Null(CorporateReturnHistory.Indexed(h with{PriceBasis="adjusted"},true));
        Assert.Null(CorporateReturnHistory.Indexed(h with{CompleteCorporateActions=false},true));
        Assert.Null(CorporateReturnHistory.Indexed(h with{Actions=new(){new(h.CoverageEnd.AddDays(1),2,0)}},true));
        Assert.Null(CorporateReturnHistory.Indexed(h with{Actions=new(){new(h.Prices[1].Day,2,0),new(h.Prices[1].Day,3,0)}},true));
        Assert.Null(CorporateReturnHistory.Indexed(h with{Currency=""},true));
        Assert.Null(CorporateReturnHistory.Indexed(h with{Prices=h.Prices.AsEnumerable().Reverse().ToList()},true));
        var json=System.Text.Json.JsonSerializer.Serialize(new AppConfig{CorporateReturnHistories=new(){h}});
        var restored=System.Text.Json.JsonSerializer.Deserialize<AppConfig>(json)!;
        restored.Normalize();
        Assert.Equal(100m,CorporateReturnHistory.Indexed(Assert.Single(restored.CorporateReturnHistories),true)![^1].Close);
    }

    [Fact]
    public void LedgerSplitNeedsMatchingUnadjustedHistoryAndUsesActualPaidDividend()
    {
        var h=CorporateFixture();
        DateTimeOffset At(int i)=>new(h.Prices[i].Day.ToDateTime(new TimeOnly(12,0)),TimeSpan.Zero);
        var buy=new PortfolioTransaction(h.InstrumentKey,At(0),PortfolioAction.Buy,1,100,0,"EUR");
        var split=new PortfolioTransaction(h.InstrumentKey,At(1),PortfolioAction.Split,2,0,0,"EUR");
        var dividend=new PortfolioTransaction(h.InstrumentKey,At(2),PortfolioAction.Dividend,2,5,0,"EUR");
        var trades=new[]{buy,split,dividend};
        Assert.Null(MarketMetrics.LedgerValuations(trades,h.Prices));
        var points=MarketMetrics.LedgerValuations(trades,h.Prices,h)!;
        Assert.Equal(new[]{100m,100m,90m},points.Select(p=>p.Value));
        Assert.Equal(new[]{100m,0m,-10m},points.Select(p=>p.ExternalFlow));
        Assert.Equal(0d,MarketMetrics.TimeWeightedReturnPercent(points));
        Assert.Null(MarketMetrics.LedgerValuations(new[]{buy,dividend},h.Prices,h));
        Assert.Null(MarketMetrics.LedgerValuations(new[]{buy,split with{Units=3},dividend},h.Prices,h));
        // A declared dividend that was not actually recorded as received is
        // never added to personal cash flow by the imported market history.
        var noPayment=MarketMetrics.LedgerValuations(new[]{buy,split},h.Prices,h)!;
        Assert.Equal(0m,noPayment[^1].ExternalFlow);
        Assert.Equal(-10d,MarketMetrics.TimeWeightedReturnPercent(noPayment));
    }

    [Fact]
    public void StrictComparisonRejectsConflictingLegacyDateSpellings()
    {
        var series=MarketMetrics.Series(new[]{
            new Candle("20200106",10,10,10,10,true),
            new Candle("2020-01-06",11,11,11,11,true),
            new Candle("20200107",12,12,12,12,true),
            new Candle("2020-01-07",12,12,12,12,true),
            new Candle("99991231",10,10,10,10,true)},rejectConflictingDays:true);
        Assert.Equal(new DatedClose(new DateOnly(2020,1,7),12),Assert.Single(series));
    }

    [Fact]
    public void CorporateImportNeedsExplicitActionArrayAndFields()
    {
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
        try
        {
            var json=System.Text.Json.JsonSerializer.Serialize(CorporateFixture());
            File.WriteAllText(path,json);
            Assert.Equal(2,CorporateReturnHistory.Read(path).Actions.Count);
            var node=System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
            node.Remove("Actions");File.WriteAllText(path,node.ToJsonString());
            Assert.Throws<InvalidDataException>(()=>CorporateReturnHistory.Read(path));
            node=System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
            node["Actions"]!.AsArray()[0]!.AsObject().Remove("CashDividend");
            File.WriteAllText(path,node.ToJsonString());
            Assert.Throws<InvalidDataException>(()=>CorporateReturnHistory.Read(path));
        }
        finally{File.Delete(path);}
    }

    [Fact]
    public void TopicAlertsAreOptInFreshAndDeduplicatedAcrossWatchesAndRefreshes()
    {
        var item=new NewsItem("Athens earthquake","https://example.org/a","A",Now);
        var old=item with{Url="https://example.org/old",PublishedAt=Now.AddHours(-25)};
        var future=item with{Url="https://example.org/future",PublishedAt=Now.AddMinutes(1)};
        var a=new TopicWatch{Name="Athens",Terms=new(){"Athens"},Notify=true};
        var b=new TopicWatch{Name="Earthquake",Terms=new(){"earthquake"},Notify=true};
        var c=new TopicWatch{Name="Not opted in",Terms=new(){"Athens"}};
        var disabled=new TopicWatch{Name="Disabled",Terms=new(){"Athens"},Notify=true,Enabled=false};
        var rows=new[]{item,item,old,future};
        var hits=TopicMatcher.NewAlerts(rows,new[]{a,b,c,disabled},Now,TimeSpan.FromHours(24),_=>false);
        var hit=Assert.Single(hits);
        Assert.Equal(new[]{"Athens","Earthquake"},hit.TopicNames);
        Assert.Equal(item,hit.Item);
        Assert.True(a.Clone().Notify);Assert.False(c.Clone().Notify);
        Assert.Empty(TopicMatcher.NewAlerts(rows,new[]{a,b},Now,TimeSpan.FromHours(24),key=>key==hit.Key));
        Assert.Empty(TopicMatcher.NewAlerts(rows,new[]{c,disabled},Now,TimeSpan.FromHours(24),_=>false));
    }
}
