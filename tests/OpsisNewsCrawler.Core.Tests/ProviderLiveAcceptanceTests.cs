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
            var reading = Assert.Single(readings, r => r.CityId == city);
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
                var quote = Assert.Single(readings, q => q.InstrumentKey == QuoteService.KeyOf(instrument));
                Assert.NotEqual(MarketPriceBasis.FuturesReference, quote.Basis);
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

    [Theory]
    [InlineData("DCOILBRENTEU")]
    [InlineData("DCOILWTICO")]
    [InlineData("DHHNGSP")]
    public async Task DailyEnergyReportsRealDatedSpotObservations(string code)
    {
        if (!Enabled) return;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(100));
        var instrument = Assert.Single(QuoteInstrument.Defaults(), i => i.Source == QuoteSource.Energy && i.Code == code);
        var readings = await new FredEnergyProvider().FetchAsync(new[] { instrument }, limit.Token);
        var now = DateTimeOffset.UtcNow;
        var quote = Assert.Single(readings, q => q.InstrumentKey == QuoteService.KeyOf(instrument) && q.Basis == MarketPriceBasis.Spot);
        var stale = FredEnergyProvider.NeedsDailyAlternative(quote, now);
        output.WriteLine($"{instrument.Symbol}: dated spot={quote.AsOf:O}, age={(now-quote.AsOf).TotalDays:F1}days, stale={stale}");
        Assert.True(quote.Price > 0);
        Assert.InRange(quote.AsOf, now.AddDays(-30), now.AddMinutes(5));
        var item = QuoteService.ToItem(instrument, quote, false);
        Assert.Equal(quote.AsOf, item.PublishedAt);
        if (stale) Assert.Contains("⚠", item.Title);
        Assert.False(stale, $"{instrument.Symbol}: provider observation is stale under production policy; daily spot is not live intraday.");
    }

    // Discovery only: the exact JSON link published by the newer official EIA WTI
    // history page. No assumption about schema, no production admission, no API key.
    [Fact]
    public async Task EiaPublishedWtiJsonDiscovery()
    {
        if (!Enabled) return;
        const string url = "https://www.eia.gov/petroleum/prices/data/12_series/D/history/PET_PRI_SPT_S1_D/RWTC.json";
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        output.WriteLine($"EIA JSON discovery: HTTP {(int)response.StatusCode}; media={response.Content.Headers.ContentType?.MediaType}");
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(limit.Token);
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        int n;
        while ((n = await stream.ReadAsync(buffer.AsMemory(), limit.Token)) > 0)
        {
            if (memory.Length + n > 4 * 1024 * 1024) throw new InvalidDataException("Discovery payload exceeds 4 MiB");
            memory.Write(buffer, 0, n);
        }
        using var doc = System.Text.Json.JsonDocument.Parse(memory.ToArray());
        var root = doc.RootElement;
        output.WriteLine($"JSON root: {root.ValueKind}; bytes={memory.Length}");
        if (root.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            foreach (var property in root.EnumerateObject().Take(12))
            {
                var value = property.Value;
                output.WriteLine($"Property {property.Name}: {value.ValueKind}");
                if (value.ValueKind == System.Text.Json.JsonValueKind.Array && value.GetArrayLength() > 0)
                {
                    var first = value[0].GetRawText();
                    var last = value[value.GetArrayLength()-1].GetRawText();
                    output.WriteLine($"Count={value.GetArrayLength()}, first={first[..Math.Min(first.Length, 400)]}, last={last[..Math.Min(last.Length, 400)]}");
                }
            }
        }
        else if (root.ValueKind == System.Text.Json.JsonValueKind.Array && root.GetArrayLength() > 0)
        {
            var first = root[0].GetRawText();
            var last = root[root.GetArrayLength()-1].GetRawText();
            output.WriteLine($"Count={root.GetArrayLength()}, first={first[..Math.Min(first.Length, 400)]}, last={last[..Math.Min(last.Length, 400)]}");
        }
        Assert.True(root.ValueKind is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array);
    }
}
