using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Windows;
using Xunit;

namespace OpsisNewsCrawler.Plugin.Tests;

[Collection("p0-gdi-soak")]
public sealed class RuntimeDemandTests
{
    [Fact]
    public void WidgetStudioPreviewUsesRealPanelAndReleasesItOnNavigation()
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-preview-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var path = Path.Combine(dir, "config.json");
                var config = new AppConfig
                {
                    BarsEnabled = false, CheckForUpdates = false, HistoryFromYahoo = false,
                    WeatherInIcon = false, HazardInIcon = false, WeatherAlertsEnabled = false,
                    BreakingEnabled = false
                };
                config.Save(path);
                config = AppConfig.ReadForImport(path);
                foreach (var category in config.Categories)
                    foreach (var feed in category.Feeds) feed.Enabled = false;
                config.Save(path);
                using var host = new TickerHost(path, null, hostedByOpsis: true, languageFollowsHost: false);
                host.Start();
                using var form = new Form { Size = new Size(1100, 800), ShowInTaskbar = false };
                using var panel = new SettingsPanel(host, showCloseButton: false) { Dock = DockStyle.Fill };
                form.Controls.Add(panel);
                form.Show();
                Assert.True(panel.SelectPage("widgets"));
                Application.DoEvents();
                var surface = Assert.IsType<Panel>(Assert.Single(panel.Controls.Find("widget-preview-surface", true)));
                Assert.Empty(surface.Controls);
                var button = Assert.Single(panel.Controls.Find("widget-preview-open", true));
                typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(button, new object[] { EventArgs.Empty });
                Application.DoEvents();
                var preview = Assert.IsType<CrawlerWidgetPanel>(Assert.Single(surface.Controls.Cast<Control>()));
                Assert.Contains("news", host.ActiveRefreshServices);
                Assert.False(host.Window.Visible);
                Assert.True(panel.SelectPage("general"));
                Application.DoEvents();
                Assert.True(preview.IsDisposed);
                Assert.Empty(surface.Controls);
                Assert.Empty(host.ActiveRefreshServices);
                host.Stop();
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        try
        {
            Assert.True(thread.Join(60000), "Widget preview test timed out");
            if (error is not null) throw new Exception("Widget preview regression", error);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void StandaloneWidgetWindowReusesOnePanelAndSurvivesSettingsNavigation()
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-widget-window-" + Guid.NewGuid().ToString("N"));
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
                    WeatherInIcon = false, HazardInIcon = false, WeatherAlertsEnabled = false, BreakingEnabled = false
                }.Save(path);
                var config = AppConfig.ReadForImport(path);
                foreach (var category in config.Categories)
                    foreach (var feed in category.Feeds) feed.Enabled = false;
                config.Save(path);
                using var host = new TickerHost(path);
                host.Start();
                using var form = new Form { Size = new Size(1100, 800), ShowInTaskbar = false };
                using var settings = new SettingsPanel(host, showCloseButton: false) { Dock = DockStyle.Fill };
                form.Controls.Add(settings);
                form.Show();
                Assert.True(settings.SelectPage("widgets"));
                Application.DoEvents();
                var open = Assert.Single(settings.Controls.Find("widget-window-open", true));
                typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(open, new object[] { EventArgs.Empty });
                Application.DoEvents();
                var window = Assert.Single(Application.OpenForms.Cast<Form>(), f => f.Name == "crawler-widget-news");
                Assert.Same(window, host.ShowStandaloneWidget("news"));
                Assert.IsType<CrawlerWidgetPanel>(Assert.Single(window.Controls.Cast<Control>()));
                Assert.Contains("news", host.ActiveRefreshServices);
                Assert.False(host.Window.Visible);
                Assert.True(settings.SelectPage("general"));
                form.Close();
                Application.DoEvents();
                Assert.True(window.Visible);
                Assert.Contains("news", host.ActiveRefreshServices);
                Assert.Null(host.ShowStandaloneWidget("invalid"));
                var work = Screen.FromControl(window).WorkingArea;
                var width = Math.Min(380, work.Width);
                var height = Math.Min(300, work.Height);
                window.Bounds = new Rectangle(work.Left + Math.Min(30, work.Width-width),
                    work.Top + Math.Min(30, work.Height-height), width, height);
                Application.DoEvents();
                var savedBounds = window.Bounds;
                window.Close();
                Application.DoEvents();
                Assert.Empty(host.ActiveRefreshServices);
                var reopened = host.ShowStandaloneWidget("news");
                Assert.NotNull(reopened);
                Assert.NotSame(window, reopened);
                Assert.Equal(savedBounds, reopened!.Bounds);
                Assert.Equal(WidgetWindowPlacement.Capture(savedBounds),
                    AppConfig.ReadForImport(path).StandaloneWidgetPlacements["news"]);
                host.Stop();
                Assert.True(reopened!.IsDisposed);
                Assert.Empty(host.ActiveRefreshServices);
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        try
        {
            Assert.True(thread.Join(60000), "Standalone widget test timed out");
            if (error is not null) throw new Exception("Standalone widget regression", error);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ImportedBarVisibilityChangesRealWindowsWithoutStoppingWidgetDemand()
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                AppConfig Make(bool bars)
                {
                    var c = new AppConfig
                    {
                        BarsEnabled = bars, Position = TickerPosition.Top,
                        CheckForUpdates = false, HistoryFromYahoo = false,
                        WeatherInIcon = false, HazardInIcon = false, WeatherAlertsEnabled = false,
                        BreakingEnabled = true, MainSlotA = "news", MainSlotB = ""
                    };
                    var seed = Path.Combine(dir, "import-seed.json");
                    c.Save(seed);
                    c = AppConfig.ReadForImport(seed);
                    foreach (var category in c.Categories)
                        foreach (var feed in category.Feeds) feed.Enabled = false;
                    return c;
                }
                var path = Path.Combine(dir, "config.json");
                Make(false).Save(path);
                using var host = new TickerHost(path, null, hostedByOpsis: true, languageFollowsHost: false);
                host.Start();
                using var panel = new SettingsPanel(host, showCloseButton: false);
                host.SetWidgetVisible("breaking", true);
                Assert.False(host.Window.Visible);
                panel.ApplyImportedSettings(Make(true));
                Assert.True(host.Config.BarsEnabled);
                Assert.True(host.Window.Visible);
                panel.ApplyImportedSettings(Make(false));
                Assert.False(host.Config.BarsEnabled);
                Assert.False(host.Window.Visible);
                Assert.Contains("news", host.ActiveRefreshServices);
                host.SetWidgetVisible("breaking", false);
                Assert.Empty(host.ActiveRefreshServices);
                host.Stop();
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        try
        {
            Assert.True(thread.Join(60000), "Import visibility test timed out");
            if (error is not null) throw new Exception("Import visibility regression", error);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void HostedWeatherWarningSnapshotIsReadOnlyAndLocationBound()
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-weather-bridge-" + Guid.NewGuid().ToString("N"));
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
                    WeatherInIcon = false, HazardInIcon = false, WeatherAlertsEnabled = true, BreakingEnabled = true
                }.Save(path);
                using var host = new TickerHost(path, null, hostedByOpsis: true, languageFollowsHost: false);
                host.Start();
                host.SetWidgetVisible("breaking", true);
                var city = host.Config.ResolveAlertCity();
                host.ApplyWeatherAlertForecast(city, new[] {
                    new WeatherAlert("wind", "Άνεμος", "Wind", DateTimeOffset.UtcNow) });
                Assert.Single(host.ReadSharedWeatherWarnings(city.Lat, city.Lon));
                Assert.Empty(host.ReadSharedWeatherWarnings(city.Lat + 1, city.Lon));
                Assert.Empty(host.ReadSharedWeatherWarnings(double.NaN, city.Lon));
                Assert.False(File.Exists(path + ".weather-alerts.json"));
                host.SetWidgetVisible("breaking", false);
                Assert.Empty(host.ReadSharedWeatherWarnings(city.Lat, city.Lon));
                host.Stop();
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        try
        {
            Assert.True(thread.Join(60000), "Shared weather snapshot timed out");
            if (error is not null) throw new Exception("Shared weather snapshot regression", error);
        }
        finally { Directory.Delete(dir, true); }
    }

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
                // Standalone hosts never serve the optional Spectrum bridge.
                Assert.Empty(host.ReadSharedWeatherWarnings(city.Lat, city.Lon));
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
