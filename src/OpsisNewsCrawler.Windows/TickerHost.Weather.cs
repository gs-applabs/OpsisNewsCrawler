using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Plugin.Abstractions;
using System.Diagnostics;

namespace OpsisNewsCrawler.Windows;

/// <summary>Weather and hazard services extracted from the host; shares lifecycle and theme fields.</summary>
public sealed partial class TickerHost
{
    private readonly WeatherAlertService alertService = new();
    private readonly System.Windows.Forms.Timer alertTimer = new() { Interval = 30 * 60 * 1000 };
    private const string WeatherNoticePrefix = "weather-alert:";
    private IReadOnlyList<NewsItem> weatherAlertItems = Array.Empty<NewsItem>();
    private string? weatherAlertCityId;
    private DateTimeOffset weatherAlertObservedAt;
    internal static bool IsWeatherNotice(NewsItem item) => item.Key?.StartsWith(WeatherNoticePrefix, StringComparison.Ordinal) == true;
    private bool HasFreshWeatherForecast => started && NeedsWeatherAlerts &&
        string.Equals(weatherAlertCityId, Config.ResolveAlertCity().Id, StringComparison.Ordinal) &&
        weatherAlertObservedAt <= DateTimeOffset.UtcNow &&
        DateTimeOffset.UtcNow - weatherAlertObservedAt <= TimeSpan.FromHours(1);
    private bool HasCurrentWeatherWarning => HasFreshWeatherForecast && weatherAlertItems.Count > 0;

    /// <summary>Read-only, same-location snapshot for the existing native Spectrum weather widget.
    /// No new requests, no announcements, no all-clear assertion, no new widget and no configuration writes.</summary>
    public string[] ReadSharedWeatherWarnings(double latitude, double longitude)
    {
        if (disposed || !HostedByOpsis || !HasCurrentWeatherWarning ||
            !double.IsFinite(latitude) || !double.IsFinite(longitude) ||
            Math.Abs(latitude) > 90 || Math.Abs(longitude) > 180)
            return Array.Empty<string>();
        var city = Config.ResolveAlertCity();
        // Spectrum rounds provider locations to two decimal places. Never show a
        // warning for a different weather location or silently move either app's location.
        if (Math.Round(latitude, 2) != Math.Round(city.Lat, 2) ||
            Math.Round(longitude, 2) != Math.Round(city.Lon, 2)) return Array.Empty<string>();
        return weatherAlertItems.Take(6).Select(item =>
            string.IsNullOrWhiteSpace(item.Summary) ? item.Title : item.Title + " — " + item.Summary).ToArray();
    }

    private void ClearObsoleteWeatherWarning()
    {
        if (HasFreshWeatherForecast) return;
        if (weatherAlertCityId is null && weatherAlertItems.Count == 0) return;
        weatherAlertCityId = null;
        weatherAlertItems = Array.Empty<NewsItem>();
        RemoveInactiveWeatherNotices();
        UpdateLiveIcon();
        NewsWidgetUpdated?.Invoke();
    }

    private void RemoveInactiveWeatherNotices()
    {
        var activeKeys = weatherAlertItems.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
        if (breakingItems.RemoveAll(i => IsWeatherNotice(i) && !activeKeys.Contains(i.Key)) == 0) return;
        if (breakingActive && breakingItems.Count == 0) EndBreaking();
        else PushAll();
    }
    private WeatherAlertCheckpoint? weatherAlertCheckpoint;
    private WeatherAlertCheckpoint WeatherAlertHistory => weatherAlertCheckpoint ??=
        new WeatherAlertCheckpoint(configPath + ".weather-alerts.json");
    private bool checkingAlerts;

    /// <summary>
    /// Every 30 minutes: warnings of severe weather in the next 12 hours for the chosen city. A warning shows once like an urgent headline
    /// (with the sound) and again only after the condition has passed. These are computed from the forecast, not the official bulletin.
    /// </summary>
    private async Task CheckWeatherAlertsAsync()
    {
        if (disposed || !started || checkingAlerts || !NeedsWeatherAlerts) return;
        checkingAlerts = true;
        var epoch = startEpoch;
        var token = DemandToken("weather-alerts");
        try
        {
            var city = Config.ResolveAlertCity();
            var found = await alertService.FetchAsync(city, token);
            if (found is null || disposed || !started || token.IsCancellationRequested || epoch != startEpoch || !NeedsWeatherAlerts) return;
            void Apply()
            {
                if (disposed || !started || token.IsCancellationRequested || epoch != startEpoch || !NeedsWeatherAlerts) return;
                // Ignore a result for a city changed while the forecast request was in flight.
                if (Config.ResolveAlertCity().Id != city.Id) return;
                ApplyWeatherAlertForecast(city, found);
            }
            if (Window.IsHandleCreated && Window.InvokeRequired) Window.BeginInvoke(new Action(Apply)); else Apply();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Write($"weather alerts failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            checkingAlerts = false;
        }
    }

    // Automatic forecast warnings link to the public hazard map, not an invented official bulletin.
    private const string WeatherWarningsUrl = WeatherWarningLinks.Primary;

    private static NewsItem CreateWeatherNotice(GreekCity city, WeatherAlert alert, DateTimeOffset observedAt)
    {
        var name = Loc.IsGreek ? city.NameEl : city.NameEn;
        var text=$"⚠ {name}: {Loc.Pick(alert.TextEl,alert.TextEn)} · {Loc.T("hazard.detail.time")}: {alert.From.ToLocalTime():dd/MM/yyyy HH:mm}";
        return new NewsItem(text, WeatherWarningsUrl, Loc.T("pk.severe.weather"), observedAt,
            Summary: Loc.T("pk.automatic.warning.from.the"),
            Kind: NewsItemKind.News, Trend: -1, Breaking: true,
            Key: WeatherNoticePrefix + city.Id + ":" + alert.Kind);
    }

    // Runs on the host UI thread. The active forecast is shared with the widget,
    // but only an enabled bar consumes the persistent announcement checkpoint.
    internal void ApplyWeatherAlertForecast(GreekCity city, IReadOnlyList<WeatherAlert> alerts)
    {
        if (!started || !NeedsWeatherAlerts || city.Id != Config.ResolveAlertCity().Id) return;
        weatherAlertObservedAt = DateTimeOffset.UtcNow;
        weatherAlertCityId = city.Id;
        weatherAlertItems = alerts.DistinctBy(a => a.Kind)
            .Select(a => CreateWeatherNotice(city, a, weatherAlertObservedAt)).Take(30).ToArray();
        RemoveInactiveWeatherNotices();
        UpdateLiveIcon();
        NewsWidgetUpdated?.Invoke();
        AnnounceCurrentWeatherWarnings();
    }

    private void AnnounceCurrentWeatherWarnings()
    {
        if (!BarsOn || !HasFreshWeatherForecast) return;
        var freshKeys = WeatherAlertHistory.Update(weatherAlertItems.Select(i => i.Key![WeatherNoticePrefix.Length..]),
            DateTimeOffset.UtcNow).ToHashSet(StringComparer.Ordinal);
        var fresh = weatherAlertItems.Where(i => freshKeys.Contains(i.Key![WeatherNoticePrefix.Length..])).ToArray();
        if (fresh.Length == 0) return;
        breakingItems.AddRange(fresh);
        breakingUntil = DateTimeOffset.Now.AddMinutes(Config.BreakingDurationMinutes);
        if (!breakingActive) StartBreaking(); else PlayAlertSound();
        PushAll();
    }

    /// <summary>Shows a sample warning without writing the real forecast checkpoint.</summary>
    public void SimulateWeatherAlert()
    {
        if (!BarsOn) return;
        var item = CreateWeatherNotice(Config.ResolveAlertCity(), new WeatherAlert("test",
            "Δοκιμαστική ειδοποίηση: ισχυροί άνεμοι, ριπές έως 80 km/h",
            "Test warning: strong winds, gusts up to 80 km/h", DateTimeOffset.Now), DateTimeOffset.UtcNow);
        breakingItems.Add(item);
        breakingUntil = DateTimeOffset.Now.AddMinutes(Config.BreakingDurationMinutes);
        if (!breakingActive) StartBreaking(); else PlayAlertSound();
        PushAll();
    }

    private void EndBreaking()
    {
        if (!breakingActive) return;
        breakingActive = false;
        breakingItems = new();
        CloseLivePreview();
        Window.EndBreaking();
        PushAll();
    }

    /// <summary>For testing: behaves as if the given headline had just been published as urgent.</summary>
    public void SimulateBreaking(string title)
    {
        var item = new NewsItem(title, "https://example.com/breaking-test", "Test", DateTimeOffset.Now, "Breaking news test", null, NewsItemKind.News, 0, true);
        breakingItems = new List<NewsItem> { item };
        breakingUntil = DateTimeOffset.Now.AddMinutes(Config.BreakingDurationMinutes);
        if (!breakingActive) StartBreaking();
        PushAll();
    }

    private readonly WeatherService weather = new();

    // Bound only by Opsis 2.8's trusted PluginHost. It uses the *host-owned*
    // WeatherHub/cache for selected cities and never hands the user's location
    // to an external process or writes an extra cache file for successful results.
    public Func<double, double, Task<string>>? HostWeatherProvider { get; set; }

    private async Task<IReadOnlyList<WeatherReading>> TryHostWeatherAsync(IReadOnlyList<string> ids, CancellationToken ct)
    {
        var provider = HostWeatherProvider;
        if (!HostedByOpsis || provider is null) return Array.Empty<WeatherReading>();
        var readings = new List<WeatherReading>(ids.Count);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(12));
        foreach (var cityId in ids.Take(12))
        {
            ct.ThrowIfCancellationRequested();
            var city = GreekCities.Find(cityId);
            if (city is null) continue;
            try
            {
                var json = await provider(city.Lat, city.Lon).WaitAsync(budget.Token);
                var parsed = HostWeatherPayload.Parse(city.Id, json, DateTimeOffset.UtcNow);
                if (parsed is not null) readings.Add(parsed);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (OperationCanceledException) when (budget.IsCancellationRequested) { break; }
            catch (Exception ex) { Log.Write("Opsis shared weather unavailable: " + ex.GetType().Name); }
        }
        return readings;
    }
    private readonly System.Windows.Forms.Timer weatherTimer = new() { Interval = WeatherService.RefreshIntervalMinutes * 60 * 1000 };
    private IReadOnlyList<WeatherReading> weatherReadings = Array.Empty<WeatherReading>();
    private bool refreshingWeather;
    private bool hasWeather;
    private bool weatherFailed;
    private HashSet<string> retainedWeatherCities = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset? weatherDataAt;
    private string weatherPresentationAge="";
    public event Action? WeatherUpdated;

    // The existing one-minute maintenance tick checks only local state.
    // Rebuild visible rows solely when current/retained/unavailable changes.
    private string WeatherPresentationAge(DateTimeOffset now) =>
        string.Join("|", weatherReadings.Where(r => Config.WeatherCities.Contains(r.CityId, StringComparer.OrdinalIgnoreCase))
            .OrderBy(r => r.CityId, StringComparer.OrdinalIgnoreCase)
            .Select(r => r.CityId + ":" + HostWeatherFreshness.DisplayState(r, retainedWeatherCities.Contains(r.CityId), now)));

    private void ReconcileWeatherPresentationAge()
    {
        UpdateLiveIcon();
        if (!NeedsWeatherForBars) return;
        var signature = WeatherPresentationAge(DateTimeOffset.UtcNow);
        if (string.Equals(signature, weatherPresentationAge, StringComparison.Ordinal)) return;
        weatherPresentationAge=signature;
        PushAll();
        UpdateMiniWeather();
        WeatherUpdated?.Invoke();
    }
    private TickerWindow? miniWeather;
    private readonly TickerState miniState = new();

    private bool NeedsWeatherForBars => Needs(SlotKind.Weather) || weatherWidgetUsers > 0;

    /// <summary>Weather is fetched when a bar shows it, and for the first city when the animated icon shows it.</summary>
    private bool NeedsWeather => NeedsWeatherForBars || (BarsOn && Config.WeatherInIcon);

    private IReadOnlyList<NewsItem> WeatherForDisplay()
    {
        if (Config.WeatherCities.Count == 0) return new[] { Placeholder(Loc.T("ph.noCities")) };
        var now = DateTimeOffset.UtcNow;
        var available = weatherReadings.Where(r => HostWeatherFreshness.IsFresh(r, now, TimeSpan.FromHours(2))).ToArray();
        var byCity = available.GroupBy(r => r.CityId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var items = WeatherService.ToItems(Config.WeatherCities, available, Loc.IsGreek, Config.WeatherFields)
            .Select(item =>
            {
                if (item.Key is null || !byCity.TryGetValue(item.Key, out var reading)) return item;
                var retained = retainedWeatherCities.Contains(reading.CityId) || !HostWeatherFreshness.IsCurrent(reading, now);
                var state = retained ? Loc.T("pk.stored.data") : "";
                var provider = string.IsNullOrWhiteSpace(reading.Source) ? "" : reading.Source;
                var reported=reading.At.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
                var detail = string.Join(" · ", new[] { item.Title, state, provider, reported }.Where(s => !string.IsNullOrWhiteSpace(s)));
                return item with { Title = detail };
            }).ToArray();
        var notice = weatherFailed ? Notice(new[] { "Open-Meteo", "MET Norway" }, weatherDataAt) : null;
        if (items.Length > 0) return WithNotice(notice, items);
        return new[] { notice ?? Placeholder(hasWeather ? Loc.T("ph.weatherUnavailable") : Loc.T("ph.loadingWeather")) };
    }

    private async Task RefreshWeatherAsync()
    {
        if (disposed || !started || !NeedsWeather || refreshingWeather) return;
        var epoch = startEpoch;
        var token = DemandToken("weather");
        refreshingWeather = true;
        try
        {
            var ids = Config.WeatherCities.Distinct().ToList();
            if (!NeedsWeatherForBars) ids = ids.Take(1).ToList();   // only the icon wants it
            var shared = await TryHostWeatherAsync(ids, token);
            var missing = HostWeatherPayload.MissingCities(ids,
                shared.Where(r => HostWeatherFreshness.IsCurrent(r, DateTimeOffset.UtcNow)));
            var fallback = missing.Length == 0 ? Array.Empty<WeatherReading>() : await weather.FetchAsync(missing, token);
            token.ThrowIfCancellationRequested();
            var freshFallback = weather.LastFailed && missing.Length > 0
                ? Array.Empty<WeatherReading>()
                : fallback.Where(r => missing.Contains(r.CityId, StringComparer.OrdinalIgnoreCase)).ToArray();
            var now = DateTimeOffset.UtcNow;
            var fresh = HostWeatherFreshness.Merge(ids, shared, freshFallback, Array.Empty<WeatherReading>(), now);
            var missingFresh = HostWeatherPayload.MissingCities(ids, fresh);
            var failed = missingFresh.Length > 0;
            var readings = HostWeatherFreshness.Merge(ids, fresh, Array.Empty<WeatherReading>(),
                fallback.Concat(weatherReadings), now);
            void Apply()
            {
                if (disposed || !started || token.IsCancellationRequested || epoch != startEpoch || !NeedsWeather) return;
                hasWeather = true;
                weatherFailed = failed;
                weatherReadings = readings;
                retainedWeatherCities = missingFresh.ToHashSet(StringComparer.OrdinalIgnoreCase);
                weatherPresentationAge = WeatherPresentationAge(now);
                if (fresh.Count > 0)
                    weatherDataAt = fresh.Max(r => r.At);
                if (!failed && fresh.Count > 0 && shared.Count == 0)
                    DataCache.Save("weather", fresh.ToList()); // Opsis already caches its own weather
                foreach (var item in WeatherForDisplay().Where(x => x.Kind == NewsItemKind.Weather &&
                    x.Key is not null && !retainedWeatherCities.Contains(x.Key)).Take(15))
                    PublishSuiteEvent(new SuiteEvent(SuiteEventKind.Weather, "crawler", item.Key ?? item.Title,
                        item.Title, item.PublishedAt, item.Url, item.Summary));
                PushAll();
                UpdateMiniWeather();
                UpdateLiveIcon();
                WeatherUpdated?.Invoke();
            }
            if (Window.IsHandleCreated && Window.InvokeRequired) Window.BeginInvoke(new Action(Apply)); else Apply();
            if (started && epoch == startEpoch && (readings.Count == 0 || failed)) _ = RetryWeatherLater();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Write($"weather failed: {ex.GetType().Name}: {ex.Message}");
            if (started && epoch == startEpoch)
            {
                hasWeather = true;
                weatherFailed = true;
                retainedWeatherCities = weatherReadings.Select(r => r.CityId).ToHashSet(StringComparer.OrdinalIgnoreCase);
                weatherPresentationAge = WeatherPresentationAge(DateTimeOffset.UtcNow);
                PushAll();
                UpdateMiniWeather();
                UpdateLiveIcon();
                WeatherUpdated?.Invoke();
                _=RetryWeatherLater();
            }
        }
        finally
        {
            refreshingWeather = false;
        }
    }

    private readonly DeferredDemand weatherRetry = new();
    private Task RetryWeatherLater()
    {
        if (!NeedsWeather || disposed || !started || !activeServices.TryGetValue("weather", out var lease))
            return Task.CompletedTask;
        var token = lease.Token;
        return weatherRetry.RunAsync(token, TimeSpan.FromSeconds(60), () =>
        {
            if (!disposed && started && NeedsWeather && !token.IsCancellationRequested)
                RequestRefresh("weather", RefreshWeatherAsync);
        });
    }

    /// <summary>Where the small weather bar is: the saved place, or the middle of the primary desktop.</summary>

    public Rectangle GetMiniWeatherBounds()
    {
        var wa = (Screen.PrimaryScreen ?? Screen.AllScreens[0]).WorkingArea;
        var w = Math.Min(Config.MiniWeatherWidth, wa.Width);
        var h = Config.MiniWeatherHeight;
        var onScreen = Config.MiniWeatherX != int.MinValue && Config.MiniWeatherY != int.MinValue &&
                       Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(new Rectangle(Config.MiniWeatherX, Config.MiniWeatherY, w, h)));
        return onScreen
            ? new Rectangle(Config.MiniWeatherX, Config.MiniWeatherY, w, h)
            : new Rectangle(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2, w, h);
    }

    /// <summary>Puts the small weather bar back in the middle of the desktop.</summary>
    public void CenterMiniWeather()
    {
        Config.MiniWeatherX = int.MinValue;
        Config.MiniWeatherY = int.MinValue;
        SaveConfig();
        UpdateMiniWeather();
        MiniWeatherBoundsChanged?.Invoke();
    }

    /// <summary>Raised after the small weather bar was moved or resized with the mouse.</summary>
    public event Action? MiniWeatherBoundsChanged;

    /// <summary>Lets the user move the small weather bar with the mouse (and change its width by the ends).</summary>
    public void SetMiniWeatherEditMode(bool on) => miniWeather?.SetEditMode(on);

    public bool IsMiniWeatherEditMode => miniWeather?.IsEditMode == true;

    /// <summary>Creates, updates or removes the small weather bar of the desktop according to the settings. It is an ordinary bar (same colour, transparency, material, fading ends), only smaller, centred and on the desktop.</summary>
    private void UpdateMiniWeather()
    {
        if (disposed) return;
        if (!(BarsOn && MiniWanted))
        {
            if (miniWeather is not null)
            {
                miniWeather.StopTicker();
                miniWeather.Dispose();
                miniWeather = null;
            }
            return;
        }
        var created = miniWeather is null;
        if (created)
        {
            miniWeather = new TickerWindow(miniState, hostWindowDetector);
            WireWindow(miniWeather);
            miniWeather.PlacementEdited += b =>
            {
                Config.MiniWeatherX = b.X;
                Config.MiniWeatherY = b.Y;
                Config.MiniWeatherWidth = b.Width;
                SaveConfig();
                MiniWeatherBoundsChanged?.Invoke();
            };
        }
        var w = miniWeather!;
        ConfigureWindow(w, TickerPosition.Custom, main: false);
        w.FollowTaskbar = false;
        w.ReserveSpace = false;
        w.SetCenterWhenStatic(true);
        w.SetBackdropStyle(Config.BarBackdrop);
        w.SetBarColor(Config.BarColorMode, Config.BarCustomColor);
        w.SetBarHeight(Config.MiniWeatherHeight);
        // Only the user's choice decides: unchecked = on the desktop layer, behind every window (also when it stands in for a hidden taskbar).
        w.SetDesktopLayer(!Config.MiniWeatherOnTop);
        w.MatchDeskStrip = true;      // a chosen colour (BarColorMode) still wins: ApplyLook handles the tint first
        w.SetShape(Config.DesktopBarShape);
        w.ApplyLook();
        w.SetCustomBounds(GetMiniWeatherBounds());
        w.SetPosition(TickerPosition.Custom);
        PushTo(w, miniState, Config.MiniSlots());
        if (created) w.StartTicker();
    }

    /// <summary>After a failed run try again in a minute instead of waiting for the normal interval.</summary>
}
