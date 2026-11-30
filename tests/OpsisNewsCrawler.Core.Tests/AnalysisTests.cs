using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public class AnalysisTests
{
    private static List<decimal> Series(params double[] v) => v.Select(x => (decimal)x).ToList();

    [Fact]
    public void Backtest_RisingPrices_BuyAndHoldAndStrategyAgreeInSign()
    {
        var closes = Enumerable.Range(0, 120).Select(i => 100m + i).ToList();
        var r = Backtest.Run(closes, BacktestStrategy.SmaCross, 5, 20);
        Assert.Null(r.Problem);
        Assert.True(r.BuyHoldPercent > 100);
        Assert.True(r.StrategyPercent > 0);
        Assert.Equal(closes.Count, r.Equity.Count);
    }

    [Fact]
    public void Backtest_TooFewDays_ReportsHowManyAreNeeded()
    {
        var r = Backtest.Run(Series(1, 2, 3), BacktestStrategy.SmaCross, 20, 50);
        Assert.NotNull(r.Problem);
        Assert.Empty(r.Trades);
    }

    [Fact]
    public void Backtest_SignalIsTradedNextDay_NotOnTheSameClose()
    {
        // flat, then a jump on the day the fast average crosses: the strategy must not catch the jump day itself
        var closes = new List<decimal>();
        for (var i = 0; i < 30; i++) closes.Add(100m);
        for (var i = 0; i < 30; i++) closes.Add(100m + 10 * (i + 1));
        var r = Backtest.Run(closes, BacktestStrategy.SmaCross, 3, 10);
        Assert.NotEmpty(r.Trades);
        var first = r.Trades[0];
        Assert.True(first.EntryPrice > 100m, "entry happens after the jump has started");
        Assert.True(r.StrategyPercent < r.BuyHoldPercent);
    }

    [Fact]
    public void Backtest_RsiReversion_BuysTheDipAndSellsTheRecovery()
    {
        var closes = new List<decimal>();
        decimal p = 100;
        for (var cycle = 0; cycle < 4; cycle++)
        {
            for (var i = 0; i < 20; i++) closes.Add(p -= 2);
            for (var i = 0; i < 20; i++) closes.Add(p += 2);
        }
        var r = Backtest.Run(closes, BacktestStrategy.RsiReversion);
        Assert.Null(r.Problem);
        Assert.NotEmpty(r.Trades);
        Assert.InRange(r.MaxDrawdownPercent, 0, 100);
    }

    [Fact]
    public void FearGreed_AllRising_IsGreedy_AllFalling_IsFearful()
    {
        var up = Enumerable.Range(0, 80).Select(i => 100m + i).ToList();
        var down = Enumerable.Range(0, 80).Select(i => 200m - i).ToList();
        var greedy = FearGreed.Compute(new IReadOnlyList<decimal>[] { up, up, up });
        var fearful = FearGreed.Compute(new IReadOnlyList<decimal>[] { down, down, down });
        Assert.NotNull(greedy.Score);
        Assert.NotNull(fearful.Score);
        Assert.True(greedy.Score > 60, $"greedy {greedy.Score}");
        Assert.True(fearful.Score < 40, $"fearful {fearful.Score}");
    }

    [Fact]
    public void FearGreed_NotEnoughData_HasNoScore()
    {
        var r = FearGreed.Compute(new IReadOnlyList<decimal>[] { Series(1), Series(2) });
        Assert.Null(r.Score);
        Assert.True(r.Missing > 0);
    }

    [Fact]
    public void QuoteStore_Candles_SampledThenExact()
    {
        var path = Path.Combine(Path.GetTempPath(), "ohlc-test-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new QuoteStore(path);
            store.Record("X", "20261019", 10m);
            store.Record("X", "20261019", 12m);
            store.Record("X", "20261019", 9m);
            store.Record("X", "20261019", 11m);
            var c = store.Candles("X").Single();
            Assert.Equal((10m, 12m, 9m, 11m, false), (c.Open, c.High, c.Low, c.Close, c.Exact));

            store.RecordCandle("X", "20261019", 10m, 12.5m, 8.5m, 11m);
            c = store.Candles("X").Single();
            Assert.True(c.Exact);
            Assert.Equal(12.5m, c.High);

            store.Save();
            var again = new QuoteStore(path);
            Assert.Equal(12.5m, again.Candles("X").Single().High);
            Assert.Contains("X", again.Codes());
        }
        finally
        {
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileNameWithoutExtension(path) + "*")) File.Delete(f);
        }
    }

    [Fact]
    public void AiAssistant_ParseAnswer_JoinsTextBlocks_AndRejectsEmpty()
    {
        Assert.Equal("a\nb", AiAssistant.ParseAnswer("{\"content\":[{\"type\":\"text\",\"text\":\"a\"},{\"type\":\"text\",\"text\":\"b\"}]}"));
        Assert.Throws<AiException>(() => AiAssistant.ParseAnswer("{\"content\":[]}"));
        Assert.Throws<AiException>(() => AiAssistant.ParseAnswer("nope"));
    }
}

public class MacdAndMoodTests
{
    [Fact]
    public void Macd_RisingPrices_GivesPositiveMacdAboveZero_AndAlignedLengths()
    {
        var closes = Enumerable.Range(0, 80).Select(i => 100m + i).ToList();
        var m = Technical.Macd(closes);
        Assert.Equal(closes.Count, m.Macd.Length);
        Assert.True(double.IsNaN(m.Macd[10]));
        Assert.True(m.Macd[^1] > 0);
        Assert.False(double.IsNaN(m.Signal[^1]));
        Assert.Equal(m.Macd[^1] - m.Signal[^1], m.Histogram[^1], 9);
    }

    [Fact]
    public void Backtest_MacdCross_RunsOnATrendReversal()
    {
        var closes = new List<decimal>();
        decimal p = 100;
        for (var i = 0; i < 60; i++) closes.Add(p += 1);
        for (var i = 0; i < 60; i++) closes.Add(p -= 1);
        for (var i = 0; i < 60; i++) closes.Add(p += 1);
        var r = Backtest.Run(closes, BacktestStrategy.MacdCross);
        Assert.Null(r.Problem);
        Assert.NotEmpty(r.Trades);
    }

    [Theory]
    [InlineData("Shares surge to a record high as profits beat forecasts", 1)]
    [InlineData("Bank shares plunge after fraud probe and a profit warning", -1)]
    [InlineData("Το χρηματιστήριο σημειώνει άνοδο και κέρδη στις τράπεζες", 1)]
    [InlineData("Πτώση στη Wall Street λόγω ανησυχίας για ύφεση", -1)]
    [InlineData("Committee meets on Tuesday", 0)]
    public void Score_HasTheRightSign(string text, int sign) => Assert.Equal(sign, Math.Sign(NewsSentiment.Score(text)));

    [Fact]
    public void Score_NegationFlipsAWord()
    {
        Assert.True(NewsSentiment.Score("There is no gain for investors") < 0);
        Assert.True(NewsSentiment.Score("Η μετοχή δεν ανεβαίνει") < 0);
    }

    [Fact]
    public void PerShare_FindsTheHeadlinesOfAShare_AndAveragesTheirMood()
    {
        var ete = new QuoteInstrument(QuoteSource.Athens, "GRS003003035", "ETE", "Εθνική Τράπεζα", "National Bank", "€");
        var news = new[]
        {
            new NewsItem("Εθνική Τράπεζα: ρεκόρ κερδών", "u1", "s", DateTimeOffset.Now),
            new NewsItem("National Bank shares fall on fraud fears", "u2", "s", DateTimeOffset.Now),
            new NewsItem("Unrelated sports result", "u3", "s", DateTimeOffset.Now),
        };
        var moods = NewsSentiment.PerShare(news, new[] { ete });
        Assert.Single(moods);
        Assert.Equal(2, moods[0].Headlines);
        Assert.Equal(0, moods[0].Average, 6);   // one good, one bad
    }
    [Fact]
    public void CandleCountMatchesMergedSnapshotIncludingOverlappingDays()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "quotes.json");
        var store = new QuoteStore(path);
        Assert.Equal(0, store.CandleCount("missing"));
        store.Record("X", "20261125", 10m);
        store.Record("X", "20261126", 12m);
        store.RecordCandle("X", "20261126", 10, 13, 9, 12);
        store.RecordCandle("X", "20261127", 12, 14, 11, 13);
        Assert.Equal(3, store.CandleCount("X"));
        Assert.Equal(store.Candles("X").Count, store.CandleCount("X"));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(14)]
    [InlineData(50)]
    public void RsiSeriesMatchesEveryOriginalPrefix(int period)
    {
        var prices = Enumerable.Range(0, 400).Select(i => 100m + (decimal)Math.Sin(i / 4.0) * 17 + i / 10m).ToArray();
        var rsi = Technical.RsiSeries(prices, period);
        Assert.Equal(prices.Length, rsi.Length);
        for (var i = 0; i < prices.Length; i++)
            Assert.Equal(Technical.Rsi(prices.Take(i + 1).ToArray(), period), rsi[i]);
        var changedFuture = prices.ToArray();
        changedFuture[^1] *= 2;
        Assert.Equal(rsi.Take(rsi.Length - 1), Technical.RsiSeries(changedFuture, period).Take(rsi.Length - 1));
    }

    [Fact]
    public void InactiveHistoryArchivesWithoutLosingPricesAndRestoresOnNextRecord()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "quotes.json");
            var now = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
            var store = new QuoteStore(path);
            store.Record("old", "20240101", 10m);
            store.RecordCandle("old", "20240102", 10, 15, 9, 12);
            store.MarkBackfill("old", "20240102");
            store.Record("protected", "20240101", 3m);
            store.Record("recent", "20261129", 5m);
            store.Save();
            Assert.Equal(1, store.ArchiveInactive(new[] { "protected" }, now));
            Assert.DoesNotContain("\"old\"", File.ReadAllText(path));
            Assert.Single(Directory.GetFiles(path + ".archive", "*.json"));
            var reload = new QuoteStore(path);
            Assert.Contains("OLD", reload.Codes(), StringComparer.OrdinalIgnoreCase);
            Assert.Equal(new[] { 10m }, reload.History("old"));
            Assert.Equal(2, reload.CandleCount("old"));
            Assert.Equal(12m, reload.Candles("old")[1].Close);
            Assert.Equal("20240102", reload.BackfillDay("old"));
            reload.Record("old", "20261130", 20m);
            reload.Save();
            var again = new QuoteStore(path);
            Assert.Equal(new[] { 10m, 20m }, again.History("old"));
            Assert.Equal(3, again.CandleCount("old"));
            Assert.Single(Directory.GetFiles(path + ".archive", "*.json"));
            Assert.Equal(new[] { 3m }, again.History("protected"));
            Assert.Equal(new[] { 5m }, again.History("recent"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ArchiveWriteFailureLeavesOriginalHistoryUntouched()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "quotes.json");
            var store = new QuoteStore(path);
            store.Record("old", "20240101", 10m);
            store.Save();
            File.WriteAllText(path + ".archive", "not a directory");
            Assert.Equal(0, store.ArchiveInactive(Array.Empty<string>(), new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero)));
            Assert.Equal(new[] { 10m }, new QuoteStore(path).History("old"));
            Assert.Equal("not a directory", File.ReadAllText(path + ".archive"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ArchivedHistorySurvivesInterruptedActiveFileCommits()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "quotes.json");
            var now = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
            var store = new QuoteStore(path);
            store.Record("X", "20240101", 10m);
            store.RecordCandle("X", "20240102", 10, 15, 9, 12);
            store.MarkBackfill("X", "20240102");
            store.Save();
            Assert.Equal(1, store.ArchiveInactive(Array.Empty<string>(), now));
            // Simulate process loss after a newer closes commit but before the matching candles/backfill commits.
            File.WriteAllText(path, """{"X":{"20261130":20}}""");
            var reload = new QuoteStore(path);
            Assert.Equal(new[] { 10m, 20m }, reload.History("X"));
            Assert.Equal(3, reload.CandleCount("X"));
            Assert.Equal(12m, reload.Candles("X")[1].Close);
            Assert.Equal("20240102", reload.BackfillDay("X"));
            reload.Record("X", "20261201", 21m);
            reload.Save();
            Assert.Equal(new[] { 10m, 20m, 21m }, new QuoteStore(path).History("X"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void InvalidExistingColdCopyIsNotOverwrittenAndActiveHistoryIsRetained()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "quotes.json");
            var store = new QuoteStore(path);
            store.Record("X", "20240101", 10m);
            store.Save();
            var folder = path + ".archive";
            Directory.CreateDirectory(folder);
            var cold = Path.Combine(folder, "58.json");
            File.WriteAllText(cold, "invalid old archive");
            Assert.Equal(0, store.ArchiveInactive(Array.Empty<string>(), new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero)));
            Assert.Equal("invalid old archive", File.ReadAllText(cold));
            Assert.Equal(new[] { 10m }, new QuoteStore(path).History("X"));
        }
        finally { Directory.Delete(dir, true); }
    }

}
