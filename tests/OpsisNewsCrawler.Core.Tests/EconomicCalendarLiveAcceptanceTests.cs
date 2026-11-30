using OpsisNewsCrawler.Core;
using Xunit;
using Xunit.Abstractions;

namespace OpsisNewsCrawler.Core.Tests;

/// <summary>Opt-in live acceptance; ordinary CI must not contact external providers.</summary>
public sealed class EconomicCalendarLiveAcceptanceTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OfficialEndpointReturnsSupportedEvents(bool eurostat)
    {
        if (Environment.GetEnvironmentVariable("OPSIS_CALENDAR_LIVE_ACCEPTANCE") != "1") return;
        var provider = eurostat ? "Eurostat" : "BLS";
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var result = await EconomicCalendar.FetchUpdateAsync(eurostat, deadline.Token);
        Assert.NotEmpty(result.Events);
        Assert.All(result.Events, e =>
        {
            Assert.Equal(eurostat ? "EU" : "US", e.Country);
            Assert.StartsWith(eurostat ? "eurostat-ics-" : "bls-ics-", e.Id);
            Assert.False(string.IsNullOrWhiteSpace(e.Title));
        });
        Assert.Equal(result.Events.Count, result.Events.Select(e => e.Id).Distinct().Count());
        output.WriteLine($"{provider}: {result.Events.Count} parsed events, {result.CancelledIds.Count} explicit cancellations; endpoint and production parser exercised.");
    }
}
