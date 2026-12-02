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
        using var provider = new RssNewsProvider(requestDeadline: TimeSpan.FromSeconds(20));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var result = await provider.TestAsync(url, deadline.Token);
        output.WriteLine($"Athens public RSS {url}: {result.Count} items; {result.Error}");
        Assert.True(result.Ok, result.Error);
    }

    [Fact]
    public async Task PersonalEarningsProductionParserUsesAnonymousEstimatedDates()
    {
        if (Environment.GetEnvironmentVariable("OPSIS_CALENDAR_LIVE_ACCEPTANCE") != "1") return;
        var day=DateOnly.FromDateTime(DateTime.UtcNow);
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var entries=await EconomicCalendar.FetchPersonalEarningsAsync(day,deadline.Token);
        Assert.NotEmpty(entries);
        Assert.InRange(entries.Count,1,EconomicCalendar.PersonalEarningsLimit);
        Assert.All(entries,e=>Assert.InRange(e.EstimatedDate,day,day.AddDays(14)));
        output.WriteLine($"XOOMAR personal view: {entries.Count} validated estimates; no row values recorded.");
    }

    [Fact]
    public async Task PublicDividendEndpointNeedsNoCredentials()
    {
        if (Environment.GetEnvironmentVariable("OPSIS_CALENDAR_LIVE_ACCEPTANCE") != "1") return;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var result = await EconomicCalendar.FetchFreeDividendsAsync(new DateOnly(2026,12,1),deadline.Token);
        Assert.NotEmpty(result);
        Assert.All(result,e=>{Assert.Equal("SmarterDividends",e.Source);Assert.NotNull(e.ScheduledDate);});
        output.WriteLine($"Free public dividends: {result.Count} declared ex-date/payment entries, no key.");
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
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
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
