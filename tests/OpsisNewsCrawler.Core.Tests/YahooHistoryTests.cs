using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public class YahooHistoryTests
{
    private const string Sample = """
    {"chart":{"result":[{"meta":{"gmtoffset":10800},"timestamp":[1792400000,1792486400,1792572800],
    "indicators":{"quote":[{"open":[10.0,10.5,null],"high":[10.9,11.0,null],"low":[9.8,10.2,null],"close":[10.5,10.8,null],"volume":[1,2,3]}]}}]}}
    """;

    [Fact]
    public void Parse_ReadsDailyCandles_AndSkipsDaysWithMissingPrices()
    {
        var candles = YahooHistory.Parse(Sample);
        Assert.Equal(2, candles.Count);
        Assert.Equal(10.0m, candles[0].Open);
        Assert.Equal(11.0m, candles[1].High);
        Assert.All(candles, c => Assert.True(c.Exact));
        Assert.True(string.CompareOrdinal(candles[0].Day, candles[1].Day) < 0);
    }

    [Fact]
    public void Parse_Garbage_GivesNothing()
    {
        Assert.Empty(YahooHistory.Parse("<html>nope</html>"));
        Assert.Empty(YahooHistory.Parse("{\"chart\":{\"result\":null}}"));
    }

    [Fact]
    public void Symbols_MapTheKnownSources()
    {
        Assert.Equal("ETE.AT", YahooSymbols.For(new QuoteInstrument(QuoteSource.Athens, "GRS003003035", "ETE", "", "", "€")));
        Assert.Equal("GC=F", YahooSymbols.For(new QuoteInstrument(QuoteSource.Metals, "XAU", "XAU", "", "", "$")));
        Assert.Equal("BZ=F", YahooSymbols.For(new QuoteInstrument(QuoteSource.Energy, "DCOILBRENTEU", "BRENT", "", "", "$")));
        Assert.Equal("BTC-USD", YahooSymbols.For(new QuoteInstrument(QuoteSource.Crypto, "BTC", "BTC", "", "", "$")));
        Assert.Equal("EURUSD=X", YahooSymbols.For(new QuoteInstrument(QuoteSource.Currency, "EURUSD", "EUR/USD", "", "", "")));
        Assert.Equal("AIR.PA", YahooSymbols.For(new QuoteInstrument(QuoteSource.Euronext, "NL0000235190", "AIR", "", "", "€") { Market = "XPAR" }));
        Assert.Null(YahooSymbols.For(new QuoteInstrument(QuoteSource.Metals, "ZZZ", "ZZZ", "", "", "$")));
    }

    [Fact]
    public void StoreKey_EuronextShares_UseMarketAndIsin()
    {
        var i = new QuoteInstrument(QuoteSource.Euronext, "NL0000235190", "AIR", "", "", "€") { Market = "XPAR" };
        Assert.Equal("XPAR:NL0000235190", i.StoreKey);
        Assert.Equal("GRS1", new QuoteInstrument(QuoteSource.Athens, "GRS1", "X", "", "", "€").StoreKey);
    }

    [Fact]
    public void SpotHistoryNeverReusesLegacyFuturesAndPublishedRevisionsStayConsistent()
    {
        var path=Path.Combine(Path.GetTempPath(),"spot-history-"+Guid.NewGuid().ToString("N")+".json");
        try
        {
            var store=new QuoteStore(path);
            var inst=new QuoteInstrument(QuoteSource.Energy,"DCOILBRENTEU","Brent","","","$");
            Assert.NotEqual(inst.Code,inst.StoreKey);
            Assert.Equal(inst.StoreKey,PortfolioPosition.From(inst,1,1,"USD").StoreKey);
            Assert.Equal(inst.StoreKey,QuoteHistoryKeys.FromLedgerKey("Energy||DCOILBRENTEU"));
            Assert.True(QuoteHistoryKeys.IsLegacyAmbiguous(inst.Code));
            store.RecordCandle(inst.Code,"20261215",90,100,89,99);
            Assert.Empty(store.Candles(inst.StoreKey));
            var d=new DateTime(2026,12,15);
            store.RecordPublishedCloses(inst.StoreKey,new[]{(d,80m),(d.AddDays(1),81m)});
            store.RecordPublishedCloses(inst.StoreKey,new[]{(d,82m)});
            Assert.Equal(82m,store.PreviousClose(inst.StoreKey,"20261216"));
            Assert.Equal(82m,store.Candles(inst.StoreKey)[0].Close);
            Assert.False(store.Candles(inst.StoreKey)[0].Exact);
            Assert.Equal(99m,Assert.Single(store.Candles(inst.Code)).Close);
            store.Save();
            var reload=new QuoteStore(path);
            Assert.Equal(82m,reload.PreviousClose(inst.StoreKey,"20261216"));
        }
        finally
        {
            foreach(var file in Directory.GetFiles(Path.GetTempPath(),Path.GetFileNameWithoutExtension(path)+"*"))File.Delete(file);
        }
    }

    [Fact]
    public void MergeCandles_KeepsExactTradeFileDays_AndFillsTheRest()
    {
        var path = Path.Combine(Path.GetTempPath(), "merge-test-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new QuoteStore(path);
            store.RecordCandle("X", "20261020", 10m, 12m, 9m, 11m);
            store.MergeCandles("X", new[]
            {
                new Candle("20261019", 9m, 10m, 8m, 9.5m, true),
                new Candle("20261020", 1m, 1m, 1m, 1m, true)   // must not replace the exact day from the trade file
            });
            var c = store.Candles("X");
            Assert.Equal(2, c.Count);
            Assert.Equal(12m, c[1].High);
            Assert.Equal(9.5m, c[0].Close);
            Assert.Contains(9.5m, store.History("X"));

            store.MarkBackfill("X", "20261020");
            store.Save();
            Assert.Equal("20261020", new QuoteStore(path).BackfillDay("X"));
        }
        finally
        {
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileNameWithoutExtension(path) + "*")) File.Delete(f);
        }
    }
}

public class YahooCatalogTests
{
    private const string Chart = """
    {"chart":{"result":[{"meta":{"currency":"USD","instrumentType":"INDEX","regularMarketPrice":7761.15,"regularMarketTime":1792587600,"chartPreviousClose":7718.94,"gmtoffset":-14400,"longName":"S&P 500"},
    "timestamp":[1792400000,1792486400,1792572800],
    "indicators":{"quote":[{"open":[7700,7710,7740],"high":[7730,7750,7770],"low":[7690,7700,7730],"close":[7710,7718.94,7761.15],"volume":[1,2,3]}]}}]}}
    """;

    [Fact]
    public void ParseSnapshot_ReadsPriceNameTypeAndPreviousClose()
    {
        var s = YahooHistory.ParseSnapshot(Chart)!;
        Assert.Equal(7761.15m, s.Price);
        Assert.Equal("INDEX", s.Type);
        Assert.Equal("USD", s.Currency);
        Assert.Equal("S&P 500", s.Name);
        Assert.Equal(3, s.Candles.Count);
        Assert.Equal(7718.94m, s.PreviousClose);
    }

    [Fact]
    public void ParseSnapshot_Garbage_IsNull() => Assert.Null(YahooHistory.ParseSnapshot("<html/>"));

    [Fact]
    public void ParseSnapshotWithoutObservationTimeOrPriceIsNotALiveQuote()
    {
        Assert.Null(YahooHistory.ParseSnapshot(Chart.Replace("\"regularMarketTime\":1792587600,","")));
        Assert.Null(YahooHistory.ParseSnapshot(Chart.Replace("\"regularMarketPrice\":7761.15,","")));
    }

    [Fact]
    public void ParseHits_KeepsOnlyUsableInstrumentTypes()
    {
        var json = """{"quotes":[{"symbol":"AAPL","longname":"Apple Inc.","quoteType":"EQUITY","exchDisp":"NASDAQ"},{"symbol":"^GSPC","shortname":"S&P 500","quoteType":"INDEX","exchange":"SNP"},{"symbol":"X","quoteType":"OPTION"}]}""";
        var hits = YahooSearch.ParseHits(json);
        Assert.Equal(2, hits.Count);
        Assert.Equal("Apple Inc.", hits[0].Name);
        Assert.Equal("S&P 500", hits[1].Name);
    }

    [Fact]
    public async Task Provider_DoesNothingWhileTheSwitchIsOff()
    {
        YahooAccess.Enabled = false;
        var path = Path.Combine(Path.GetTempPath(), "yq-" + Guid.NewGuid().ToString("N") + ".json");
        var provider = new YahooQuoteProvider(new QuoteStore(path));
        var inst = new QuoteInstrument(QuoteSource.Yahoo, "^GSPC", "^GSPC", "", "", "");
        Assert.Empty(await provider.FetchAsync(new[] { inst }, CancellationToken.None));
    }

    [Fact]
    public void Presets_HaveEightGroupsAndEachFitsTheLimit()
    {
        Assert.Equal(8, YahooPresets.All.Count);   // 0.23.0 added "worldindices"
        // a "+ group" button adds one whole group, so a group must never be larger than the number of Yahoo instruments allowed
        Assert.All(YahooPresets.All, g => Assert.True(g.Items.Count <= YahooAccess.MaxInstruments, g.Key));
    }
}

public class UpdateLogicTests
{
    private static string Release(string tag, string setupUrl, string digest) => $$"""
    {"tag_name":"{{tag}}","draft":false,"prerelease":false,"html_url":"https://github.com/gs-applabs/OpsisNewsCrawler/releases/tag/{{tag}}",
     "assets":[{"name":"OpsisNewsCrawler-Setup.exe","browser_download_url":"{{setupUrl}}","digest":"{{digest}}"},
               {"name":"OpsisNewsCrawler-Setup.exe.sha256","browser_download_url":"https://github.com/gs-applabs/OpsisNewsCrawler/releases/download/{{tag}}/OpsisNewsCrawler-Setup.exe.sha256"}]}
    """;

    private const string Good = "https://github.com/gs-applabs/OpsisNewsCrawler/releases/download/v9.0.0/OpsisNewsCrawler-Setup.exe";
    private static readonly string Hex = new('a', 64);

    [Fact]
    public void Parse_NewerRelease_CarriesTheGitHubDigest_AndCanInstall()
    {
        var u = UpdateChecker.Parse(Release("v9.0.0", Good, "sha256:" + Hex.ToUpperInvariant()), new Version(0, 13, 5))!;
        Assert.Equal(new Version(9, 0, 0), u.Version);
        Assert.Equal(Hex, u.Sha256);
        Assert.Equal("v9.0.0", u.Tag);
        Assert.True(u.CanInstallAutomatically);
    }

    [Fact]
    public void Parse_SameOrOlderVersion_IsNull() =>
        Assert.Null(UpdateChecker.Parse(Release("v0.13.5", Good, "sha256:" + Hex), new Version(0, 13, 5)));

    [Fact]
    public void Parse_UntrustedDownloadHost_IsNotAccepted()
    {
        var u = UpdateChecker.Parse(Release("v9.0.0", "https://evil.example.com/releases/download/v9/OpsisNewsCrawler-Setup.exe", "sha256:" + Hex), new Version(0, 13, 5))!;
        Assert.Null(u.SetupUrl);
        Assert.False(u.CanInstallAutomatically);
    }

    [Theory]
    [InlineData("sha256:xyz")]
    [InlineData("md5:abcd")]
    [InlineData("")]
    public void ParseDigest_RejectsAnythingButSha256Hex(string digest) => Assert.Null(UpdateChecker.ParseDigest(digest));

    [Fact]
    public void IsTrustedDownloadUrl_OnlyThisRepositorysReleases()
    {
        Assert.True(UpdateChecker.IsTrustedDownloadUrl(Good));
        Assert.False(UpdateChecker.IsTrustedDownloadUrl("http://github.com/gs-applabs/OpsisNewsCrawler/releases/download/v1/x.exe"));
        Assert.False(UpdateChecker.IsTrustedDownloadUrl("https://github.com/other/repo/releases/download/v1/x.exe"));
        Assert.False(UpdateChecker.IsTrustedDownloadUrl("https://user@github.com/gs-applabs/OpsisNewsCrawler/releases/download/v1/x.exe"));
    }

    [Fact]
    public void NewConfig_ChecksForUpdates_ButMigrationPreservesExplicitOptOut()
    {
        Assert.True(new AppConfig().CheckForUpdates);
        var path = Path.Combine(Path.GetTempPath(), "cfg-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "{\"CheckForUpdates\": false}");
            var old = AppConfig.Load(path);
            Assert.False(old.CheckForUpdates);
            Assert.Equal(1, old.UpdateLogicVersion);
            old.Save(path);
            Assert.False(AppConfig.Load(path).CheckForUpdates);
            File.WriteAllText(path, "{}");
            Assert.True(AppConfig.Load(path).CheckForUpdates); // omitted key still gets the normal default
        }
        finally { File.Delete(path); }
    }
}

public sealed class YahooCatalogueTests
{
    [Fact]
    public async Task ManualSearchOptOutNeverStartsNetwork()
    {
        Assert.Empty(await YahooSearch.SearchAsync("TEST", CancellationToken.None, explicitlyEnabled: false));
    }

    [Fact]
    public void CatalogueSymbolsAreUniqueAndNamed()
    {
        var all = YahooPresets.All.SelectMany(g => g.Items).ToList();
        Assert.True(all.Count >= 100);
        Assert.Equal(all.Count, all.Select(i => i.Symbol).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(all, i => { Assert.False(string.IsNullOrWhiteSpace(i.NameEl)); Assert.False(string.IsNullOrWhiteSpace(i.NameEn)); });
    }

    [Fact]
    public void EveryGroupIsListedWithoutAFilter() =>
        Assert.Equal(YahooPresets.All.Sum(g => g.Items.Count), YahooPresets.Filter(null, "").Count);

    [Theory]
    [InlineData(null, "gold", "GC=F")]
    [InlineData(null, "ΧΡΥΣΟΣ", "GC=F")]            // Greek name, capitals, no accent
    [InlineData(null, "εθνικη", "ETE.AT")]            // accents ignored
    [InlineData("indices", "dax", "^GDAXI")]
    [InlineData("crypto", "btc", "BTC-USD")]
    [InlineData(null, "ΓΕΚ", "GEKTERNA.AT")]
    public void FilterFindsByNameOrSymbolInEitherLanguage(string? group, string text, string expected) =>
        Assert.Contains(YahooPresets.Filter(group, text), x => x.Item.Symbol == expected);

    [Fact]
    public void GroupFilterKeepsOnlyThatGroup() =>
        Assert.All(YahooPresets.Filter("currencies", ""), x => Assert.Equal("currencies", x.GroupKey));

    [Fact]
    public void NoMatchGivesNothing() => Assert.Empty(YahooPresets.Filter(null, "zzzzqq"));
}
