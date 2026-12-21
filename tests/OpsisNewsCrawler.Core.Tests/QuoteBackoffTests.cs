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

    private sealed class Provider : IQuoteProvider
    {
        public int Calls;
        public bool Works;
        public QuoteSource Source => QuoteSource.Metals;
        public Task<IReadOnlyList<MarketQuote>> FetchAsync(IReadOnlyList<QuoteInstrument> instruments, CancellationToken ct)
        {
            Calls++;
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<MarketQuote>>(Works
                ? instruments.Select(i => new MarketQuote(i.Symbol, i.Symbol, 1m, null, DateTimeOffset.UtcNow)).ToArray()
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
        var provider = new Provider();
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

    [Fact] public async Task CancelledRunDoesNotCountAsAFailure()
    {
        var (service, _, _) = New();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(service, cancelled.Token));
        Assert.Null(service.Backoff(QuoteSource.Metals));
    }
}
