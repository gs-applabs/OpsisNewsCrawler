using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Plugin.Abstractions;
using OpsisNewsCrawler.Windows;

namespace OpsisNewsCrawler.OpsisPlugin;

/// <summary>
/// Plugin entry point for Opsis - Desktop Customization. The host must create it and call it on its UI thread.
/// Hosted, the crawler never creates its own tray icon: its commands are offered through <see cref="GetTrayMenuItems"/>
/// and its settings are a tab of the host.
/// </summary>
public sealed class OpsisNewsCrawlerPlugin : IOpsisNewsCrawlerPlugin, IPluginProfileAware, IPluginWidgetProvider, IPluginHostSettingsAware, IPluginUpdateSource
{
    public const string NavigationKey = "OpsisNewsCrawler";

    private readonly TickerController _controller = new();

    public OpsisNewsCrawlerPlugin()
    {
        // Diagnostics: when Opsis cannot show the plugin, crawler.log says which step failed.
        Log.Write($"Plugin {AboutTexts.Version} created inside {AppDomain.CurrentDomain.FriendlyName} (runtime {Environment.Version}).");
        _controller.SettingsRequested += OnSettingsRequested;
    }

    /// <inheritdoc />
    public event Action<string>? NavigationRequested;

    private void OnSettingsRequested()
    {
        // Preferred: the host shows the plugin's own tab. If nobody subscribed, open a settings window instead.
        if (NavigationRequested is { } navigate) navigate(NavigationKey);
        else _controller.ShowFallbackSettings();
    }

    public string Id => "giorstergiopoulos.opsisnewscrawler";
    public string Name => "Opsis News Crawler";
    // This is the plugin PRODUCT version used by Opsis to choose the newest installed copy.
    // DLL AssemblyVersion/FileVersion are intentionally pinned at 1.0.0.0 for ABI identity.
    public string Version => AboutTexts.Version;
    public PluginUpdateSource GetUpdateSource() => new("gs-applabs/OpsisNewsCrawler", "NewsCrawler-Plugin.zip");

    public void Start()
    {
        try { _controller.Start(); Log.Write("Plugin started."); }
        catch (Exception ex) { Log.Write($"Plugin Start failed: {ex}"); throw; }
    }
    public void Stop() => _controller.Stop();

    /// <summary>Tray commands control only the bars. Host Stop remains the full runtime shutdown.</summary>
    private void CloseCrawler()
    {
        _controller.SetBarsVisible(false);
        Log.Write("Crawler bars closed from the tray menu.");
    }

    private void OpenCrawler()
    {
        _controller.SetBarsVisible(true);
        Log.Write("Crawler bars opened from the tray menu.");
    }
    public void Pause() => _controller.Pause();
    public void Resume() => _controller.Resume();
    public void Refresh() => _controller.Refresh();
    public void SetMode(string mode) => _controller.SetMode(TickerParsing.ParseMode(mode));
    public void SetPosition(string position) => _controller.SetPosition(TickerParsing.ParsePosition(position));

    public void SetTheme(bool dark, int background, int surface, int border, int text, int textMuted, int accent, double opacity)
    {
        _controller.Context.AcceptTheme(dark);
        Theme.SetColors(dark, Color.FromArgb(background), Color.FromArgb(surface), Color.FromArgb(border),
            Color.FromArgb(text), Color.FromArgb(textMuted), Color.FromArgb(accent), Theme.Opacity);
    }

    public void SetHardwareProfile(string tier) => _controller.SetHostTier(tier);

    /// <summary>Optional Opsis host P0 handshake. No plugin contract ABI change:
    /// the trusted host discovers this method by name and supplies its own
    /// cached WeatherHub callback for the cities configured in Crawler.</summary>
    public void SetOpsisP0Environment(bool safeMode, bool shellHold, Func<double, double, Task<string>> weatherProvider)
    {
        ArgumentNullException.ThrowIfNull(weatherProvider);
        _controller.Context.AcceptSafeMode(safeMode);
        _controller.Context.AcceptShellHold(shellHold);
        _controller.ConfigureP0Environment(safeMode, shellHold, weatherProvider);
    }

    /// <summary>Optional, ABI-preserving read of the already active local forecast warning.</summary>
    public string[] ReadSharedWeatherWarnings(double latitude, double longitude) =>
        _controller.ReadSharedWeatherWarnings(latitude, longitude);

    /// <summary>Optional Opsis 2.8 host-owned settings. No UI creation,
    /// changes to process-global Opsis.UI or file writes.</summary>
    public void SetHostSettings(PluginHostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _controller.Context.AcceptTheme(settings.Dark);
        _controller.Context.AcceptLanguage(settings.Language);
        _controller.Context.AcceptTier(settings.HardwareTier);
        _controller.Context.AcceptUiScale(settings.UiScalePercent);
        _controller.LanguageFromHost = true;
        Loc.SetLanguage(_controller.Context.Snapshot.Language);
        _controller.SetHostTier(settings.HardwareTier);
    }

    public void SetLanguage(string code)
    {
        _controller.LanguageFromHost = true;
        _controller.Context.AcceptLanguage(code);
        Loc.SetLanguage(code);
    }

    public PluginAboutInfo GetAboutInfo() => new(
        Name,
        Version,
        "Μπάρα ειδήσεων και τιμών για την επιφάνεια εργασίας: RSS ανά κατηγορία, τιμές Euronext Athens, μετάλλων και πετρελαίου, δύο μπάρες.",
        "News and price bar for the desktop: RSS per category, Euronext Athens, metals and oil prices, two bars.",
        "gs-applabs",
        "MIT",
        new[]
        {
            new PluginAboutSection("Βοήθεια / Οδηγίες", "Help / Instructions", AboutTexts.Guide),
            new PluginAboutSection("Άδεια χρήσης", "License", AboutTexts.License),
            new PluginAboutSection("Ιστορικό εκδόσεων", "Version history", AboutTexts.History),
        });

    public IReadOnlyList<PluginMenuItem> GetTrayMenuItems() => BuildTrayMenu(
        OnSettingsRequested, Refresh,
        () => { if (_controller.IsPaused) Resume(); else Pause(); }, CloseCrawler, OpenCrawler);

    /// <summary>
    /// The commands the crawler adds to Opsis' tray menu. The welcome guide and the Opsis family window are NOT here: inside Opsis the host offers them itself,
    /// once (the standalone program has them in its own tray menu).
    /// </summary>
    public static IReadOnlyList<PluginMenuItem> BuildTrayMenu(Action settings, Action refresh, Action pauseResume, Action close, Action open) => new[]
    {
        new PluginMenuItem("news.separator", "", "", () => { }, IsSeparator: true),
        new PluginMenuItem("news.settings", "News Crawler — Ρυθμίσεις", "News Crawler — Settings", settings),
        new PluginMenuItem("news.refresh", "News Crawler — Ανανέωση", "News Crawler — Refresh", refresh),
        new PluginMenuItem("news.pause", "News Crawler — Παύση / Συνέχεια", "News Crawler — Pause / Resume", pauseResume),
        new PluginMenuItem("news.close", "News Crawler — Απόκρυψη μπαρών", "News Crawler — Hide bars", close),
        new PluginMenuItem("news.open", "News Crawler — Εμφάνιση μπαρών", "News Crawler — Show bars", open),
    };

    /// <summary>Host desktop widgets use the common Opsis palette and only in-memory data.</summary>
    public IReadOnlyList<PluginWidget> GetWidgets() => new[]
    {
        new PluginWidget("crawler-news", "Ειδήσεις", "News", () => _controller.CreateView(h => new CrawlerWidgetPanel(h, "news"))),
        new PluginWidget("crawler-markets", "Αγορές", "Markets", () => _controller.CreateView(h => new CrawlerWidgetPanel(h, "markets"))),
        new PluginWidget("crawler-weather", "Καιρός", "Weather", () => _controller.CreateView(h => new CrawlerWidgetPanel(h, "weather"))),
        new PluginWidget("crawler-breaking", "Έκτακτες", "Breaking", () => _controller.CreateView(h => new CrawlerWidgetPanel(h, "breaking"))),
        new PluginWidget("crawler-history", "Σαν σήμερα", "On this day", () => _controller.CreateView(h => new CrawlerWidgetPanel(h, "history")))
    };

    public IReadOnlyList<PluginNavigationItem> GetNavigationItems() =>
        new[]
        {
            new PluginNavigationItem(
                NavigationKey,
                "News Crawler",
                "News Crawler",
                () =>
                {
                    try { return _controller.CreateView(h => new SettingsPanel(h, showCloseButton: false, showAboutTabs: false) { HostThemeLocked = true }); }
                    catch (Exception ex) { Log.Write($"Plugin settings page failed: {ex}"); throw; }
                },
                90)
        };
}

/// <summary>Bridges the plugin API to the real ticker (the same TickerHost the standalone app uses).</summary>
internal sealed class TickerController
{
    private TickerHost? _host;
    private SettingsForm? _fallbackSettings;

    public HostContextState Context { get; } = new(hosted: true);
    public bool IsPaused => _host?.Paused ?? false;

    private bool hostSafeMode;
    private bool runtimeActive;
    internal bool CanCreateView => runtimeActive && _guard.IsOwner && !hostSafeMode;
    internal string[] ReadSharedWeatherWarnings(double latitude, double longitude) =>
        CanCreateView && _host is not null
            ? _host.ReadSharedWeatherWarnings(latitude, longitude) : Array.Empty<string>();
    internal event Action? AvailabilityChanged;

    internal Control CreateView(Func<TickerHost, Control> factory) => new OwnedCrawlerView(this, factory);

    internal string UnavailableText => Loc.T(hostSafeMode ? "plugin.inactive.safeMode" :
        StandaloneRunning ? "plugin.inactive.standalone" : "plugin.inactive.stopped");
    private bool startRequested;
    private bool shellHold;
    private Func<double, double, Task<string>>? weatherProvider;

    public void ConfigureP0Environment(bool safeMode, bool hold, Func<double, double, Task<string>> provider)
    {
        var wasSafe = hostSafeMode;
        hostSafeMode = safeMode;
        shellHold = hold;
        weatherProvider = provider;
        if (safeMode)
        {
            runtimeActive = false;
            AvailabilityChanged?.Invoke();
            _fallbackSettings?.Hide();
            _fallbackSettings?.Dispose();
            _fallbackSettings = null;
        }
        if (_host is not null)
        {
            _host.HostSafeMode = safeMode;
            _host.HostWeatherProvider = provider;
            // Stop before reconfiguring shell positions so Safe Mode cannot start a refresh.
            if (safeMode) _host.Stop();
            _host.SetHostShellHold(hold);
        }
        // Temporary host suspension does not change the user's requested state.
        if (wasSafe && !safeMode && startRequested) StartCore();
        else if (wasSafe != safeMode) AvailabilityChanged?.Invoke();
    }

    public void SetHostTier(string? tier)
    {
        Context.AcceptTier(tier);
        _host?.SetHostTier(Context.Snapshot.PerformanceTier);
    }

    /// <summary>The host (Opsis) told us its language: the crawler's own language setting is then ignored.</summary>
    private bool languageFromHost;
    public bool LanguageFromHost
    {
        get => languageFromHost;
        set { languageFromHost = value; if (_host is not null) _host.LanguageFollowsHost = value; }
    }

    public event Action? SettingsRequested;

    public TickerHost Host
    {
        get
        {
            if (!_guard.IsOwner || hostSafeMode)
                throw new InvalidOperationException("Crawler runtime has no ownership.");
            if (_host is null)
            {
                if (LanguageFromHost) Loc.SetLanguage(Context.Snapshot.Language);
                _host = new TickerHost(null, null, hostedByOpsis: true, languageFollowsHost: LanguageFromHost);
                _host.SetHostTier(Context.Snapshot.PerformanceTier);
                _host.HostSafeMode = hostSafeMode;
                _host.SetHostShellHold(shellHold);
                _host.HostWeatherProvider = weatherProvider;
                if (!_host.Config.ThemeIndependentMigrated)
                {
                    _host.Config.ThemeIndependentMigrated = true;
                    _host.Config.ThemeMode = "host";
                    try { _host.Config.Save(); } catch (Exception) { }
                }
                _host.ApplyConfig(); // HostedByOpsis changes the default for reserving screen space
                _host.SettingsRequested += () => SettingsRequested?.Invoke();
            }
            return _host;
        }
    }

    public void ShowFallbackSettings()
    {
        if (!CanCreateView)
        {
            MessageBox.Show(UnavailableText, "Opsis News Crawler", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _fallbackSettings ??= new SettingsForm(Host);
        _fallbackSettings.ShowSettings();
    }

    private readonly InstanceGuard _guard = new();

    /// <summary>True when the stand-alone program is running: the plugin then starts no second bar (one crawler, one settings file).</summary>
    public bool StandaloneRunning { get; private set; }

    public void Start()
    {
        startRequested = true;
        StartCore();
    }

    private void StartCore()
    {
        if (hostSafeMode)
        {
            Log.Write("Crawler disabled by Opsis Safe Mode.");
            return;
        }
        if (!_guard.TryAcquire())
        {
            StandaloneRunning = true;
            runtimeActive = false;
            AvailabilityChanged?.Invoke();
            Log.Write("Plugin: the stand-alone Opsis News Crawler is running; the plugin does not start a second bar.");
            return;
        }
        StandaloneRunning = false;
        try
        {
            Host.Start();
            runtimeActive = true;
            AvailabilityChanged?.Invoke();
        }
        catch
        {
            runtimeActive = false;
            AvailabilityChanged?.Invoke();
            // If cleanup itself fails, retain ownership rather than allowing a second writer.
            _host?.Stop();
            _host?.Dispose();
            _host = null;
            _guard.Release();
            throw;
        }
    }

    public void Stop()
    {
        startRequested = false;
        runtimeActive = false;
        StandaloneRunning = false;
        // Remove host-owned child controls before releasing the configuration lease.
        AvailabilityChanged?.Invoke();
        _fallbackSettings?.Hide();
        _fallbackSettings?.Dispose();
        _fallbackSettings = null;
        _host?.Stop();
        _host?.Dispose();
        _host = null;
        _guard.Release();
    }
    public void SetBarsVisible(bool visible)
    {
        if (visible && !CanCreateView) Start();
        if (CanCreateView)
        {
            if (visible) Host.CancelSnooze();
            Host.SetBarsEnabled(visible);
        }
    }

    public void Pause() => _host?.Pause();
    public void Resume() => _host?.Resume();
    public void Refresh() => _host?.Refresh();
    public void SetMode(TickerMode mode) { if (CanCreateView) Host.SetMode(mode); }
    public void SetPosition(TickerPosition position) { if (CanCreateView) Host.SetPosition(position); }
}


/// <summary>Stable shell for host-cached pages/widgets. Never construct a second
/// runtime while standalone owns the mutex. Release content before ownership
/// transfer, and recreate it on a later explicit start.</summary>
internal sealed class OwnedCrawlerView : UserControl
{
    private readonly TickerController owner;
    private readonly Func<TickerHost, Control> factory;
    private Control? content;
    private bool syncing, releasing, viewDisposed;
    private readonly Label unavailable = new()
    {
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
        Padding = new Padding(12), AutoEllipsis = true, AccessibleRole = AccessibleRole.StaticText
    };

    public OwnedCrawlerView(TickerController owner, Func<TickerHost, Control> factory)
    {
        this.owner = owner;
        this.factory = factory;
        Dock = DockStyle.Fill;
        Controls.Add(unavailable);
        owner.AvailabilityChanged += Sync;
        Loc.Changed += Sync;
        Sync();
    }

    private void Sync()
    {
        if (Disposing || IsDisposed || viewDisposed || syncing || releasing) return;
        syncing = true;
        try
        {
        if (owner.CanCreateView)
        {
            if (content is null && Visible)
            {
                content = factory(owner.Host);
                content.Dock = DockStyle.Fill;
                Controls.Add(content);
                content.BringToFront();
            }
            unavailable.Visible = content is null;
        }
        else
        {
            ReleaseContent();
            unavailable.Text = owner.UnavailableText;
            unavailable.RightToLeft = Loc.IsRtl ? RightToLeft.Yes : RightToLeft.No;
            unavailable.Visible = true;
        }
        }
        finally { syncing = false; }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (owner is not null) Sync();
    }

    private void ReleaseContent()
    {
        if (content is null || releasing) return;
        releasing = true;
        var previous = content;
        content = null;
        try
        {
            if (previous is SettingsPanel settings) settings.FlushPendingChanges();
        }
        finally
        {
            Controls.Remove(previous);
            previous.Dispose();
            releasing = false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !viewDisposed)
        {
            viewDisposed = true;
            owner.AvailabilityChanged -= Sync;
            Loc.Changed -= Sync;
            ReleaseContent();
        }
        base.Dispose(disposing);
    }
}
