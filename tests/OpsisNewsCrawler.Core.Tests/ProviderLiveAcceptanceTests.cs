using OpsisNewsCrawler.Core;
using Xunit;
using Xunit.Abstractions;

namespace OpsisNewsCrawler.Core.Tests;

/// <summary>Separate opt-in real provider acceptance. No network during normal deterministic CI.</summary>
public sealed class ProviderLiveAcceptanceTests(ITestOutputHelper output)
{
    private static bool Enabled => Environment.GetEnvironmentVariable("OPSIS_PROVIDER_LIVE_ACCEPTANCE") == "1";

    [Fact]
    public async Task CurrentWeatherCoversTwoRealCities()
    {
        if (!Enabled) return;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(55));
        var cities = new[] { "athens", "patras" };
        var readings = await new WeatherService().FetchAsync(cities, limit.Token);
        var now = DateTimeOffset.UtcNow;
        foreach (var city in cities)
        {
            var reading = Assert.Single(readings.Where(r => r.CityId == city));
            output.WriteLine($"{city}: source={reading.Source}, observed={reading.At:O}, age={(now-reading.At).TotalMinutes:F1}min");
            Assert.True(HostWeatherFreshness.IsCurrent(reading, now), $"{city}: stale or invalid observation");
        }
    }

    [Fact]
    public async Task SevereWeatherForecastAndMapResolverUsePublicSources()
    {
        if (!Enabled) return;
        var city = GreekCities.Find("athens")!;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var alerts = await new WeatherAlertService().FetchAsync(city, limit.Token);
        Assert.NotNull(alerts); // empty valid forecast is not a provider failure
        output.WriteLine($"Computed forecast warnings: {alerts.Count}; not official bulletins.");
        using var http = WeatherWarningLinks.CreateClient();
        var url = await WeatherWarningLinks.ResolveAsync(http, limit.Token);
        output.WriteLine($"Meteo map resolver: {url ?? "unavailable"}");
        Assert.NotNull(url);
    }

    [Fact]
    public async Task SpotMetalsUseActualProviderObservationTimes()
    {
        if (!Enabled) return;
        var dir = Path.Combine(Path.GetTempPath(), "crawler-live-metals-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var instruments = QuoteInstrument.Defaults().Where(i => i.Source == QuoteSource.Metals && i.Enabled).ToArray();
            var readings = await new GoldApiMetalsProvider(new QuoteStore(Path.Combine(dir,"quotes.json"))).FetchAsync(instruments, limit.Token);
            var now = DateTimeOffset.UtcNow;
            foreach (var instrument in instruments)
            {
                var quote = Assert.Single(readings.Where(q => q.InstrumentKey == QuoteService.KeyOf(instrument)));
                output.WriteLine($"{instrument.Symbol}: observed={quote.AsOf:O}, age={(now-quote.AsOf).TotalMinutes:F1}min, delayed={quote.Delayed}");
                Assert.True(quote.Price > 0);
                Assert.InRange(quote.AsOf, now.AddMinutes(-30), now.AddMinutes(5));
                var item = QuoteService.ToItem(instrument, quote, false);
                Assert.Equal(quote.AsOf, item.PublishedAt);
                Assert.Contains(quote.AsOf.ToLocalTime().ToString("dd/MM HH:mm", System.Globalization.CultureInfo.InvariantCulture), item.Title);
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task DailyEnergyReportsRealDatedSpotObservations()
    {
        if (!Enabled) return;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(100));
        var instruments = QuoteInstrument.Defaults().Where(i => i.Source == QuoteSource.Energy && i.Enabled).ToArray();
        var readings = await new FredEnergyProvider().FetchAsync(instruments, limit.Token);
        var now = DateTimeOffset.UtcNow;
        foreach (var instrument in instruments)
        {
            var quote = Assert.Single(readings.Where(q => q.InstrumentKey == QuoteService.KeyOf(instrument)));
            var stale = FredEnergyProvider.NeedsDailyAlternative(quote, now);
            output.WriteLine($"{instrument.Symbol}: dated spot={quote.AsOf:O}, age={(now-quote.AsOf).TotalDays:F1}days, stale={stale}");
            Assert.True(quote.Price > 0);
            Assert.Equal(MarketPriceBasis.Spot, quote.Basis);
            Assert.InRange(quote.AsOf, now.AddDays(-30), now.AddMinutes(5));
            Assert.Equal(quote.AsOf, QuoteService.ToItem(instrument,quote,false).PublishedAt);
            Assert.False(stale, $"{instrument.Symbol}: provider observation is stale under production policy; daily spot is not live intraday.");
        }
    }
}
