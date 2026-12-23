using System.Net.Http;
using OpsisNewsCrawler.Core;
using Xunit;
using Xunit.Abstractions;

namespace OpsisNewsCrawler.Core.Tests;

/// <summary>Opt-in live acceptance; ordinary CI must not contact external providers.</summary>
public sealed class EconomicCalendarLiveAcceptanceTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(AppConfig.AthensIssuerFeed)]
    [InlineData(AppConfig.AthensCorporateActionsFeed)]
    [InlineData(AppConfig.AthensFinancialDataFeed)]
    public async Task OfficialAthensFeedsAreReadableWithoutCredentials(string url)
    {
        if (Environment.GetEnvironmentVariable("OPSIS_CALENDAR_LIVE_ACCEPTANCE") != "1") return;
        var route = RedirectGuardHandler.ClassifyProxyRoute(new Uri(url), HttpClient.DefaultProxy, out _);
        output.WriteLine($"Athens proxy route classification: {route} (no address or credentials logged).");
        using var provider = new RssNewsProvider(requestDeadline: TimeSpan.FromSeconds(20));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var result = await provider.TestAsync(url, deadline.Token);
        output.WriteLine($"Athens public RSS {url}: {result.Count} items; {result.Error}");
        Assert.True(result.Ok, result.Error);
    }

    [Fact]
    public async Task PublicDividendEndpointNeedsNoCredentials()
    {
        if (Environment.GetEnvironmentVariable("OPSIS_CALENDAR_LIVE_ACCEPTANCE") != "1") return;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        // A fixed historical fixture ages out of the free API window. Use one
        // recent weekday, with no retry or date sweep after access refusal.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var day = today.AddDays(-1);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(-1);
        Assert.True(EconomicCalendar.IsFreeDividendDate(day,today));
        output.WriteLine($"Requested free dividend date (UTC): {day:yyyy-MM-dd}");
        var result = await EconomicCalendar.FetchFreeDividendsAsync(day,deadline.Token);
        Assert.NotEmpty(result);
        Assert.All(result,e=>{Assert.Equal("SmarterDividends",e.Source);Assert.NotNull(e.ScheduledDate);});
        output.WriteLine($"Free public dividends: {result.Count} declared ex-date/payment entries, no key.");
    }

    [Theory]
    [InlineData(-8,false)]
    [InlineData(-7,true)]
    [InlineData(-1,true)]
    [InlineData(0,true)]
    [InlineData(30,true)]
    [InlineData(31,false)]
    public void FreeDividendDateWindowIsInclusive(int offset,bool expected)
    {
        var today = new DateOnly(2026,12,23);
        Assert.Equal(expected,EconomicCalendar.IsFreeDividendDate(today.AddDays(offset),today));
    }

    [Fact]
    public async Task OfficialBlsDataReturnsBothMonthlySeries()
    {
        if (Environment.GetEnvironmentVariable("OPSIS_CALENDAR_LIVE_ACCEPTANCE") != "1") return;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var result = await EconomicCalendar.FetchBlsObservationsAsync(deadline.Token);
        Assert.Contains(result, o => o.SeriesId == EconomicCalendar.BlsCpiSeries);
        Assert.Contains(result, o => o.SeriesId == EconomicCalendar.BlsUnemploymentSeries);
        Assert.All(result, o => Assert.Equal(1, o.Month.Day));
        output.WriteLine($"BLS public data: {result.Count} monthly observations across two series.");
    }

    [Fact]
    public async Task OfficialEurostatDataReturnsBothMonthlySeries()
    {
        if (Environment.GetEnvironmentVariable("OPSIS_CALENDAR_LIVE_ACCEPTANCE") != "1") return;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(65));
        var result = await EconomicCalendar.FetchEurostatObservationsAsync(deadline.Token);
        Assert.Contains(result, o => o.SeriesId == EconomicCalendar.EurostatInflationSeries);
        Assert.Contains(result, o => o.SeriesId == EconomicCalendar.EurostatUnemploymentSeries);
        Assert.All(result, o => Assert.Equal(1, o.Month.Day));
        output.WriteLine($"Eurostat public data: {result.Count} monthly observations across two EU-27 series.");
    }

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
