using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class QuoteBackoffTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    public QuoteBackoffTests() => Directory.CreateDirectory(folder);
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Provider(Clock clock) : IQuoteProvider
    {
        public int Calls;
        public bool Works;
        public DateTimeOffset? ObservationTime;
        public QuoteSource Source => QuoteSource.Metals;
        public Task<IReadOnlyList<MarketQuote>> FetchAsync(IReadOnlyList<QuoteInstrument> instruments, CancellationToken ct)
        {
            Calls++;
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<MarketQuote>>(Works
                ? instruments.Select(i => new MarketQuote(i.Symbol, i.Symbol, 1m, null, ObservationTime ?? clock.GetUtcNow())).ToArray()
                : Array.Empty<MarketQuote>());
        }
    }

    private static QuoteInstrument Metal(string code) => new(QuoteSource.Metals, code, code, code, code, "$", enabled: true);

    // Instruments are passed as "also needed", so no price cache of the signed-in user is written by the test.
    private static Task Run(QuoteService service, CancellationToken ct = default, params QuoteInstrument[] wanted) =>
        service.FetchItemsAsync(Array.Empty<QuoteInstrument>(), false, ct,
            alsoNeeded: wanted.Length > 0 ? wanted : new[] { Metal("XAU") });

    private (QuoteService Service, Provider Provider, Clock Clock) New()
    {
        var clock = new Clock();
        var provider = new Provider(clock);
        return (new QuoteService(new QuoteStore(Path.Combine(folder, "q.json")), new[] { provider }, clock), provider, clock);
    }

    [Fact] public async Task FailingSourceIsAskedWithGrowingPausesUpToHalfAnHour()
    {
        var (service, provider, clock) = New();
        var expected = new[] { 30, 60, 120, 240, 480, 960, 1800, 1800 };
        for (var i = 0; i < expected.Length; i++)
        {
            await Run(service);
            Assert.Equal(i + 1, provider.Calls);
            var backoff = service.Backoff(QuoteSource.Metals)!.Value;
            Assert.Equal(i + 1, backoff.Failures);
            Assert.Equal(TimeSpan.FromSeconds(expected[i]), backoff.RetryAt - clock.Now);
            // Every timer tick inside the pause asks nothing and still reports the failure.
            clock.Now = backoff.RetryAt.AddSeconds(-1);
            await Run(service);
            Assert.Equal(i + 1, provider.Calls);
            Assert.Contains(QuoteSource.Metals, service.LastFailed);
            clock.Now = backoff.RetryAt;
        }
    }

    [Fact] public async Task SuccessUserRefreshAndAChangedListEndThePause()
    {
        var (service, provider, clock) = New();
        await Run(service);
        service.ResetBackoff();
        await Run(service);
        Assert.Equal(2, provider.Calls);
        await Run(service, default, Metal("XAU"), Metal("XAG"));
        Assert.Equal(3, provider.Calls);
        Assert.Equal(1, service.Backoff(QuoteSource.Metals)!.Value.Failures);
        clock.Now = clock.Now.AddHours(1);
        provider.Works = true;
        await Run(service, default, Metal("XAU"), Metal("XAG"));
        Assert.Null(service.Backoff(QuoteSource.Metals));
        Assert.Empty(service.LastFailed);
    }

    [Fact]
    public void FailedYahooAttemptStillReservesTheFullQuoteInterval()
    {
        var cache = new System.Collections.Concurrent.ConcurrentDictionary<string,(MarketQuote? Quote,DateTimeOffset At)>();
        var now = new DateTimeOffset(2026,12,21,6,0,0,TimeSpan.Zero);
        Assert.True(FinanceSourcePolicy.TryReserveQuote(cache,"A",now));
        Assert.False(FinanceSourcePolicy.TryReserveQuote(cache,"A",now.AddMinutes(14)));
        Assert.True(FinanceSourcePolicy.TryReserveQuote(cache,"B",now));
        Assert.True(FinanceSourcePolicy.TryReserveQuote(cache,"A",now.AddMinutes(15)));
        Assert.Null(cache["A"].Quote);
        var quote = new MarketQuote("A","A",1m,null,now);
        cache["A"] = (quote,now);
        Assert.True(FinanceSourcePolicy.TryReserveQuote(cache,"A",now.AddMinutes(15)));
        Assert.Equal(quote,cache["A"].Quote);
    }

    [Fact]
    public void ConcurrentYahooReservationsPermitOnlyOneAttemptPerSymbol()
    {
        var cache = new System.Collections.Concurrent.ConcurrentDictionary<string,(MarketQuote? Quote,DateTimeOffset At)>();
        var now = DateTimeOffset.UtcNow;
        var accepted = 0;
        Parallel.For(0,16,_ => { if(FinanceSourcePolicy.TryReserveQuote(cache,"A",now)) Interlocked.Increment(ref accepted); });
        Assert.Equal(1,accepted);
    }

    private sealed class MarketProvider : IQuoteProvider
    {
        public QuoteSource Source => QuoteSource.Euronext;
        public IReadOnlyList<MarketQuote> Results = Array.Empty<MarketQuote>();
        public Task<IReadOnlyList<MarketQuote>> FetchAsync(IReadOnlyList<QuoteInstrument> instruments, CancellationToken ct)
            => Task.FromResult(Results);
    }

    private static QuoteInstrument Share(string market, string code) =>
        new(QuoteSource.Euronext, code, "SAME", market, market, "€") { Market = market };

    [Fact]
    public async Task SameTickerInDifferentMarketsUsesItsOwnPriceAndPartialFallbackCannotTriggerAlerts()
    {
        var clock = new Clock();
        var provider = new MarketProvider();
        var service = new QuoteService(new QuoteStore(Path.Combine(folder, "market.json")), new[] { provider }, clock);
        var paris = Share("XPAR", "FR0000000001");
        var amsterdam = Share("XAMS", "NL0000000002");
        var at = clock.Now;
        var a = new MarketQuote("SAME", "Paris", 20m, 1m, at) { InstrumentKey = QuoteService.KeyOf(paris) };
        var b = new MarketQuote("SAME", "Amsterdam", 90m, -1m, at) { InstrumentKey = QuoteService.KeyOf(amsterdam) };
        provider.Results = new[] { b, a };
        Assert.Equal(2, (await service.FetchItemsAsync(new[] { paris, amsterdam }, false, default)).Count);
        Assert.Equal(20m, service.LatestByKey[QuoteService.KeyOf(paris)].Price);
        Assert.Equal(90m, service.LatestByKey[QuoteService.KeyOf(amsterdam)].Price);
        provider.Results = new[] { a with { AsOf = at.AddMinutes(1), Price = 21m } };
        var partial = await service.FetchItemsAsync(new[] { paris, amsterdam }, false, default);
        Assert.Equal(2, partial.Count);
        Assert.StartsWith("⚠ ", partial[1].Title);
        Assert.Equal(at, service.StaleSources[QuoteSource.Euronext]);
        Assert.Single(service.LastQuotes);
        var retained = Assert.Single(service.LastDisplayQuotes, p => p.Instrument.Code == amsterdam.Code);
        Assert.True(retained.Cached);
        Assert.True(retained.IsStale(clock.Now));
        Assert.Equal(90m, retained.Quote!.Price);
        Assert.False(service.LatestByKey.ContainsKey(QuoteService.KeyOf(amsterdam)));
        provider.Results = new[] { a with { AsOf = at.AddDays(-1), Price = 1m }, b with { AsOf = at.AddMinutes(2) } };
        var regressed = await service.FetchItemsAsync(new[] { paris, amsterdam }, false, default);
        Assert.StartsWith("⚠ ", regressed[0].Title);
        Assert.Contains("21,00", regressed[0].Title);
        Assert.False(service.LatestByKey.ContainsKey(QuoteService.KeyOf(paris)));
        Assert.Single(service.LastQuotes);
        provider.Results = new[] { a with { AsOf = at.AddMinutes(3), Price = 22m }, b with { AsOf = at.AddMinutes(3) } };
        await service.FetchItemsAsync(new[] { paris, amsterdam }, false, default);
        Assert.Empty(service.StaleSources);
        Assert.Equal(2, service.LastQuotes.Count);
    }

    [Fact]
    public async Task AmbiguousLegacySymbolCannotBeAssignedToTwoDifferentHoldings()
    {
        var clock = new Clock();
        var provider = new MarketProvider { Results = new[] { new MarketQuote("SAME", "Unknown", 99m, null, clock.Now) } };
        var service = new QuoteService(new QuoteStore(Path.Combine(folder, "legacy.json")), new[] { provider }, clock);
        var positions = new[] { Share("XPAR", "FR0000000001"), Share("XAMS", "NL0000000002") };
        Assert.Empty(await service.FetchItemsAsync(positions, false, default));
        Assert.Empty(service.LatestByKey);
        Assert.Empty(service.LastQuotes);
    }

    private sealed class EnergyProvider : IQuoteProvider
    {
        public QuoteSource Source => QuoteSource.Energy;
        public IReadOnlyList<MarketQuote> Results = Array.Empty<MarketQuote>();
        public Task<IReadOnlyList<MarketQuote>> FetchAsync(IReadOnlyList<QuoteInstrument> instruments, CancellationToken ct)
            => Task.FromResult(Results);
    }

    [Fact]
    public async Task EnergyFuturesAreDisplayedSeparatelyAndNeverSubstituteForSpotValuation()
    {
        var clock = new Clock();
        var provider = new EnergyProvider();
        var service = new QuoteService(new QuoteStore(Path.Combine(folder, "energy.json")), new[] { provider }, clock);
        var inst = new QuoteInstrument(QuoteSource.Energy, "DCOILBRENTEU", "BRENT", "Brent", "Brent", "$/bbl");
        var key = QuoteService.KeyOf(inst);
        var spot = new MarketQuote("BRENT", "Brent", 80m, 1m, clock.Now.AddDays(-1))
            { InstrumentKey = key, Basis = MarketPriceBasis.Spot };
        var futures = new MarketQuote("BZ=F", "Brent", 90m, -1m, clock.Now)
            { InstrumentKey = key, Basis = MarketPriceBasis.FuturesReference };
        provider.Results = new[] { futures, spot };
        var rows = await service.FetchItemsAsync(new[] { inst }, false, default);
        Assert.Equal(2, rows.Count);
        Assert.StartsWith("BZ=F · ", rows[1].Source);
        Assert.EndsWith("(Yahoo)", rows[1].Source);
        Assert.Equal("Brent", rows[0].Source);
        Assert.Equal(80m, service.LatestByKey[key].Price);
        Assert.Equal(80m, Assert.Single(service.LastQuotes).Quote.Price);
        // After the daily observation becomes old it remains visible, but is no longer actionable.
        clock.Now = clock.Now.AddDays(10);
        provider.Results = new[] { spot, futures with { AsOf = clock.Now } };
        var staleRows = await service.FetchItemsAsync(new[] { inst }, false, default);
        Assert.Equal(2, staleRows.Count);
        Assert.Contains("⚠", staleRows[0].Title);
        Assert.Contains(spot.AsOf.ToString("dd/MM/yyyy"), staleRows[0].Title);
        Assert.Equal(spot.AsOf, service.StaleSources[QuoteSource.Energy]);
        Assert.Empty(service.LatestByKey);
        Assert.Empty(service.LastQuotes);
        provider.Results = new[] { futures with { AsOf = clock.Now } };
        Assert.Equal(2, (await service.FetchItemsAsync(new[] { inst }, false, default)).Count);
        Assert.Empty(service.LatestByKey);
    }

    [Fact]
    public async Task SuccessfulButOldSpotResponseIsVisibleAndNotActionable()
    {
        var (service, provider, clock) = New();
        provider.Works = true;
        provider.ObservationTime = clock.Now.AddMinutes(-31);
        var inst = Metal("XAU");
        var rows = await service.FetchItemsAsync(new[] { inst }, false, default);
        var row = Assert.Single(rows);
        Assert.Contains("⚠", row.Title);
        Assert.Equal(provider.ObservationTime.Value, row.PublishedAt);
        Assert.Equal(provider.ObservationTime.Value, service.StaleSources[QuoteSource.Metals]);
        Assert.Empty(service.LatestByKey);
        Assert.Empty(service.LastQuotes);
        provider.ObservationTime = clock.Now;
        rows = await service.FetchItemsAsync(new[] { inst }, false, default);
        Assert.DoesNotContain("⚠", Assert.Single(rows).Title);
        Assert.Single(service.LatestByKey);
        Assert.Empty(service.StaleSources);
        provider.ObservationTime = clock.Now.AddHours(1);
        rows = await service.FetchItemsAsync(new[] { inst }, false, default);
        Assert.Equal(clock.Now, Assert.Single(rows).PublishedAt);
        Assert.Empty(service.LatestByKey);
        Assert.Empty(service.LastQuotes);
    }

    [Fact]
    public void AthensNeverReplacesMissingOrInvalidTradeTimeWithDownloadTime()
    {
        var now = new DateTimeOffset(2026,12,23,12,0,0,TimeSpan.Zero);
        Assert.False(AthensDelayedFileProvider.TryTradeTime("",now,out _));
        Assert.False(AthensDelayedFileProvider.TryTradeTime("2026-12-23",now,out _));
        Assert.False(AthensDelayedFileProvider.TryTradeTime("invalid",now,out _));
        Assert.False(AthensDelayedFileProvider.TryTradeTime("2026-12-23T12:06:00Z",now,out _));
        Assert.True(AthensDelayedFileProvider.TryTradeTime("2026-12-13T10:00:00Z",now,out var old));
        Assert.Equal(now.AddDays(-10).AddHours(-2),old);
        Assert.True(AthensDelayedFileProvider.TryTradeTime("2026-12-23T13:00:00+02:00",now,out var local));
        Assert.Equal(now.AddHours(-1),local);
    }

    [Fact] public async Task CancelledRunDoesNotCountAsAFailure()
    {
        var (service, _, _) = New();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(service, cancelled.Token));
        Assert.Null(service.Backoff(QuoteSource.Metals));
    }

    [Fact]
    public void DailyEnergyReservationIncludesFailedAttempts()
    {
        var cache = new System.Collections.Concurrent.ConcurrentDictionary<string,(MarketQuote? Quote,DateTimeOffset At)>();
        var now = DateTimeOffset.UtcNow;
        var hour = TimeSpan.FromHours(1);
        Assert.True(FinanceSourcePolicy.TryReserveQuote(cache,"DHHNGSP",now,hour));
        Assert.False(FinanceSourcePolicy.TryReserveQuote(cache,"DHHNGSP",now.AddMinutes(59),hour));
        Assert.True(FinanceSourcePolicy.TryReserveQuote(cache,"DHHNGSP",now.AddHours(1),hour));
    }
}
