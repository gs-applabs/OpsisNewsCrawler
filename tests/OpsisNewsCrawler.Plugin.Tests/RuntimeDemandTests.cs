using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Windows;
using Xunit;

namespace OpsisNewsCrawler.Plugin.Tests;

[Collection("p0-gdi-soak")]
public sealed class RuntimeDemandTests
{
    [Fact]
    public void DisabledBarsAndUpdatesDoNotStartRefreshServicesOrLoadMarketHistory()
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-demand-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var path = Path.Combine(dir, "config.json");
                new AppConfig
                {
                    BarsEnabled = false, CheckForUpdates = false, HistoryFromYahoo = false,
                    WeatherInIcon = false, HazardInIcon = false, WeatherAlertsEnabled = false
                }.Save(path);
                using var host = new TickerHost(path);
                Assert.False(host.MarketStoreInitialized);
                host.Start();
                Assert.Empty(host.ActiveRefreshServices);
                Assert.False(host.HasActiveRefreshTimers);
                Assert.True(!host.AutomaticUpdatesActive, "Automatic updates must stay disabled after migration");
                Assert.True(!host.MarketStoreInitialized, "Disabled market feature must not load history");
                host.Config.CheckForUpdates = true;
                host.ApplyConfig();
                Assert.True(host.AutomaticUpdatesActive);
                host.Config.CheckForUpdates = false;
                host.ApplyConfig();
                Assert.False(host.AutomaticUpdatesActive);
                Assert.Empty(host.ActiveRefreshServices);
                // No live network is needed for this isolated demand check.
                foreach (var category in host.Config.Categories)
                    foreach (var feed in category.Feeds) feed.Enabled = false;
                host.Config.BreakingEnabled = true;
                host.SetWidgetVisible("breaking", true);
                Assert.Equal(new[] { "news" }, host.ActiveRefreshServices);
                Assert.False(host.Window.Visible);
                Assert.False(host.MarketStoreInitialized);
                host.SetWidgetVisible("breaking", true);
                host.SetWidgetVisible("breaking", false);
                Assert.Equal(new[] { "news" }, host.ActiveRefreshServices);
                host.Config.BreakingEnabled = false;
                host.ApplyConfig();
                Assert.Empty(host.ActiveRefreshServices);
                Assert.Empty(host.WidgetSnapshot("breaking"));
                host.Config.BreakingEnabled = true;
                host.ApplyConfig();
                Assert.Equal(new[] { "news" }, host.ActiveRefreshServices);
                host.SetWidgetVisible("breaking", false);
                Assert.Empty(host.ActiveRefreshServices);
                // The same forecast service now serves an explicitly visible breaking widget.
                // Inject deterministic forecast results into the real UI-thread consumer.
                host.Config.WeatherAlertsEnabled = true;
                host.ApplyConfig();
                Assert.Empty(host.ActiveRefreshServices);
                host.SetWidgetVisible("breaking", true);
                Assert.Equal(new[] { "news", "weather-alerts" }, host.ActiveRefreshServices);
                var city = host.Config.ResolveAlertCity();
                host.ApplyWeatherAlertForecast(city, new[] {
                    new WeatherAlert("wind", "Άνεμος", "Wind", DateTimeOffset.UtcNow),
                    new WeatherAlert("rain", "Βροχή", "Rain", DateTimeOffset.UtcNow) });
                var warnings = host.WidgetSnapshot("breaking");
                Assert.Equal(2, warnings.Count);
                Assert.All(warnings, i => Assert.True(TickerHost.IsWeatherNotice(i)));
                Assert.All(warnings, i => Assert.Equal("https://www.meteo.gr/alerts.cfm", i.Url));
                Assert.False(host.Window.Visible);
                Assert.False(File.Exists(path + ".weather-alerts.json"));
                host.ApplyWeatherAlertForecast(city, Array.Empty<WeatherAlert>());
                Assert.Empty(host.WidgetSnapshot("breaking"));
                host.SetWidgetVisible("breaking", false);
                Assert.Empty(host.ActiveRefreshServices);
                Assert.True(host.RefreshAfterResumeAsync(TimeSpan.FromSeconds(6)).IsCompletedSuccessfully);
                Assert.False(host.ResumeRefreshPending);
                host.Stop();
                Assert.False(host.HasActiveRefreshTimers);
                Assert.False(host.MarketStoreInitialized);
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        try
        {
            Assert.True(thread.Join(60000), "Demand test timed out");
            if (error is not null) throw new Exception("Runtime demand regression", error);
        }
        finally { Directory.Delete(dir, true); }
    }
}
