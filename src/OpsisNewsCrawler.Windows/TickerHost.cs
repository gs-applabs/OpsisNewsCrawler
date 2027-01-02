using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Plugin.Abstractions;
using System.Diagnostics;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// Owns the bars (the main one, and optionally a second one inside the taskbar), their state, the settings and the
/// news / quotes refresh loops. Used by the standalone app and by the Opsis plugin. Create and use it on the UI thread.
/// </summary>
public sealed partial class TickerHost : IDisposable
{
    private static readonly TimeSpan MinRefreshGap = TimeSpan.FromSeconds(30);

    private readonly string configPath;
    private readonly Func<IntPtr, bool>? hostWindowDetector;
    private readonly SynchronizationContext? uiContext;
    private CancellationTokenSource? resumeDelay;
    private readonly RssNewsProvider news = new();
    private QuoteService? quoteService;
    private QuoteService quotes => quoteService ??= new QuoteService();
    private readonly System.Windows.Forms.Timer refreshTimer = new();
    private readonly System.Windows.Forms.Timer quoteTimer = new();
    private readonly System.Windows.Forms.Timer snoozeTimer = new();
    private bool snoozed;
    private readonly CancellationTokenSource cts = new();
    private readonly CancellationToken lifetimeToken;
    private readonly RefreshScheduler refreshScheduler = new();
    private readonly ReadStore readStore = new();

    /// <summary>What the user taught the program about urgent news ("not breaking", muted source / topic); local only.</summary>
    private readonly BreakingFeedback breakingFeedback = BreakingFeedback.Load();

    /// <summary>Articles kept with Ctrl+click.</summary>
    public ReadLaterStore ReadLater { get; } = new();
    private List<NewsItem> allItems = new();
    private IReadOnlyList<NewsItem> stockItems = Array.Empty<NewsItem>();
    private bool refreshing;
    private bool refreshingQuotes;
    private bool pendingForced;
    private DateTimeOffset? newsDataAt;
    private List<string> newsFailedFeeds=new();
    private bool newsPartial;
    private bool hasRealItems;
    private bool hasQuotes;
    private bool disposed;
    private bool started;
    private int startEpoch; // discard delayed checks from a stopped session
    private int newsWidgetUsers; // visible instances only, including across monitors
    private int marketWidgetUsers, weatherWidgetUsers, breakingWidgetUsers;
    private bool BreakingWidgetDemand => breakingWidgetUsers > 0 && Config.BreakingEnabled;
    private IReadOnlyList<NewsItem> breakingWidgetItems = Array.Empty<NewsItem>();
    private bool NewsWidgetActiveCategory => newsWidgetUsers > 0 &&
        (IsActiveCategory(WidgetStudio.Resolve(Config.WidgetProfiles, "news").NewsCategoryId) ||
        Config.FindCategory(WidgetStudio.Resolve(Config.WidgetProfiles, "news").NewsCategoryId) is null);
    private readonly Dictionary<string, DateTimeOffset> newsWidgetFetchAttempt =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Local only: a changed RSS category refreshes the visible News widget
    /// without broadcasting a fake headline to Chronikologio/other plugins.</summary>
    public event Action? NewsWidgetUpdated;
    private CancellationTokenSource? sessionCts;
    private CancellationToken SessionToken => sessionCts?.Token ?? lifetimeToken;
    private CrawlerEventDispatch? suiteDispatcher;

    private void PublishSuiteEvent(SuiteEvent message)
    {
        if (disposed || !started) return;
        (suiteDispatcher ??= new CrawlerEventDispatch(SuiteEventHub.Publish)).TryPublish(message);
    }

    // breaking news
    private readonly System.Windows.Forms.Timer breakingTimer = new() { Interval = 5000 };
    private List<NewsItem> breakingItems = new();
    private bool breakingActive;
    private DateTimeOffset breakingUntil;
    private LivePreviewForm? livePreview;
    private string? breakingVideoContext;

    public AppConfig Config { get; }

    /// <summary>One in-memory-only snapshot for a host desktop widget; no network requests.</summary>
    public IReadOnlyList<NewsItem> WidgetSnapshot(string widget) => widget switch
    {
        "news" => NewsWidgetSnapshot(),
        "markets" => stockItems.Where(x => x.Kind == NewsItemKind.Quote).Take(30).ToArray(),
        "weather" => WeatherForDisplay().Where(x => x.Kind == NewsItemKind.Weather).Take(30).ToArray(),
        "breaking" => BreakingWidgetSnapshot(),
        "history" => PluginFeeds.FindRich("san-simera") is not null || PluginFeeds.Find("san-simera") is not null
            ? PluginFeedForDisplay("san-simera").Take(30).ToArray() : Array.Empty<NewsItem>(),
        _ => Array.Empty<NewsItem>()
    };

    /// <summary>Scroll state of the main bar.</summary>
    public TickerState State { get; } = new();

    /// <summary>Scroll state of the second bar (inside the taskbar).</summary>
    public TickerState State2 { get; } = new();

    /// <summary>Number of periodic refresh operations currently executing.</summary>
    public int RunningRefreshes => refreshScheduler.RunningCount;
    /// <summary>Successful RSS payload bytes; local process counter (not an upload).</summary>
    public long NetworkReceivedBytes => news.DownloadedBytes;

    /// <summary>The main bar.</summary>
    public TickerWindow Window { get; }

    /// <summary>The second bar, inside the taskbar; null while it is switched off.</summary>
    public TickerWindow? SecondWindow { get; private set; }

    // One extra bar per other monitor (settings "Monitors"), each with its own scroll state.
    private readonly Dictionary<string, (TickerWindow Window, TickerState State)> monitorWindows = new();

    private IEnumerable<TickerWindow> ExtraWindows => monitorWindows.Values.Select(v => v.Window);

    /// <summary>A newer release found by the last check (automatic or "Check now"), or null.</summary>
    public UpdateInfo? AvailableUpdate { get; private set; }
    private readonly SemaphoreSlim releaseCheckGate = new(1, 1);

    /// <summary>Raised on the UI thread when an update check found a newer release.</summary>
    public event Action<UpdateInfo>? UpdateFound;

    /// <summary>Asks GitHub about a newer release. Returns null for "up to date", throws only network exceptions.</summary>
    public async Task<UpdateInfo?> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        if (HostedByOpsis) return null;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken, ct);
        return await CheckForUpdatesCoreAsync(linked.Token);
    }

    private async Task<UpdateInfo?> CheckForUpdatesCoreAsync(CancellationToken token)
    {
        await releaseCheckGate.WaitAsync(token);
        try
        {
            AvailableUpdate = null;
            var current = Version.TryParse(AboutTexts.Version, out var v) ? v : new Version(0, 0);
            var found = await UpdateChecker.CheckAsync(current, token);
            token.ThrowIfCancellationRequested();
            Config.LastUpdateCheck = DateTimeOffset.Now;
            SaveConfig();
            AvailableUpdate = found;
            if (found is not null && !disposed)
            {
                void Raise() => UpdateFound?.Invoke(found);
                if (Window.IsHandleCreated && Window.InvokeRequired) Window.BeginInvoke(new Action(Raise)); else Raise();
            }
            return found;
        }
        finally { releaseCheckGate.Release(); }
    }

    private readonly System.Windows.Forms.Timer updateTimer = new() { Interval = (int)TimeSpan.FromHours(24).TotalMilliseconds };
    private bool autoChecking;
    private CancellationTokenSource? updateLease;

    /// <summary>Legacy standalone announcement callback. Used only when no exclusive presenter is registered.</summary>
    public event Action<UpdateInfo>? UpdateAnnounce;

    /// <summary>One standalone presentation owner; returns whether the selected channel accepted submission.
    /// Hosted plugins never announce their own updates. Set on the UI thread.</summary>
    public Func<UpdateInfo, bool>? UpdateNotificationPresenter { get; set; }
    private bool presentingUpdateNotification;
    private CancellationToken? pendingUpdateAnnouncementRetry;

    /// <summary>Raised after an update setup was handed to its helper: the program must end now so the installer can replace its files.</summary>
    public event Action? ExitRequested;

    public void RequestExit() => ExitRequested?.Invoke();

    /// <summary>About 30 seconds after the start and then every 24 hours (GearWin's logic); while offline it asks again after a minute, up to four times.</summary>
    private async Task AutoCheckForUpdatesAsync()
    {
        if (HostedByOpsis || !started || !Config.CheckForUpdates || autoChecking || disposed) return;
        var checkEpoch = startEpoch;
        var token = updateLease?.Token ?? SessionToken;
        autoChecking = true;
        try
        {
            for (var attempt = 0; attempt < 4 && started && checkEpoch == startEpoch && !disposed && Config.CheckForUpdates && !token.IsCancellationRequested; attempt++)
            {
                try
                {
                    var found = await CheckForUpdatesCoreAsync(token);
                    if (!started || checkEpoch != startEpoch || token.IsCancellationRequested || !Config.CheckForUpdates) return;
                    // Inside Opsis the balloon is Opsis' job (the card in the settings still shows the update); never while a full-screen app is in front.
                    if (found is not null && !HostedByOpsis && UpdateAnnouncePolicy.ShouldAnnounce(Config.LastNotifiedUpdate, found.Tag))
                    {
                        if (Window.IsHandleCreated && Native.IsFullscreenAppActive(Window.Handle, hostWindowDetector))
                        {
                            _ = RetryUpdateAnnounceLater(token);
                            return;
                        }
                        if (!Window.IsHandleCreated)
                        {
                            _ = RetryUpdateAnnounceLater(token);
                            return;
                        }
                        // Recheck session, version and consent at the actual UI
                        // presentation boundary; do not mark a queued message seen.
                        try { Window.BeginInvoke(new Action(() => PresentAutomaticUpdate(found, checkEpoch, token))); }
                        catch (InvalidOperationException) when (!Window.IsHandleCreated || disposed)
                        {
                            if (!disposed && !token.IsCancellationRequested)
                                _ = RetryUpdateAnnounceLater(token);
                        }
                    }
                    return;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    if (disposed || token.IsCancellationRequested) return;
                    await Task.Delay(TimeSpan.FromMinutes(1), token).ConfigureAwait(true);   // offline: wait for the network
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            autoChecking = false;
        }
    }

    private void PresentAutomaticUpdate(UpdateInfo found, int epoch, CancellationToken token)
    {
        if (presentingUpdateNotification || disposed || !started || HostedByOpsis ||
            epoch != startEpoch || token.IsCancellationRequested || !Config.CheckForUpdates ||
            AvailableUpdate?.Tag != found.Tag) return;
        if (!UpdateAnnouncePolicy.ShouldAnnounce(Config.LastNotifiedUpdate, found.Tag)) return;
        if (!Window.IsHandleCreated || Native.IsFullscreenAppActive(Window.Handle, hostWindowDetector))
        {
            _ = RetryUpdateAnnounceLater(token);
            return;
        }

        presentingUpdateNotification = true;
        try
        {
            bool Present()
            {
                if (UpdateNotificationPresenter is { } presenter) return presenter(found);
                // Keep the old public event callable, but never fan out a
                // visual notification to several competing legacy owners.
                if (UpdateAnnounce is not { } legacy || legacy.GetInvocationList().Length != 1) return false;
                legacy(found);
                return true;
            }

            var submitted = UpdateAnnouncePolicy.TryAnnounce(Config.LastNotifiedUpdate, found.Tag, Present, tag =>
            {
                Config.LastNotifiedUpdate = tag;
                SaveConfig();
            });
            if (!submitted && !disposed && epoch == startEpoch && !token.IsCancellationRequested)
                _ = RetryUpdateAnnounceLater(token);
        }
        catch (Exception ex)
        {
            Log.Write($"Release notification: {ex.GetType().Name}");
            if (!disposed && epoch == startEpoch && !token.IsCancellationRequested)
                _ = RetryUpdateAnnounceLater(token);
        }
        finally { presentingUpdateNotification = false; }
    }

    private async Task RetryUpdateAnnounceLater(CancellationToken token)
    {
        // At most one deferred retry for this update lifetime. Periodic
        // checks and queued UI failures must not multiply delay tasks.
        if (disposed || !started || !Config.CheckForUpdates || token.IsCancellationRequested ||
            pendingUpdateAnnouncementRetry == token) return;
        pendingUpdateAnnouncementRetry = token;
        int epoch = startEpoch;
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(15), token).ConfigureAwait(true);
            if (pendingUpdateAnnouncementRetry != token) return;
            pendingUpdateAnnouncementRetry = null;
            if (!disposed && started && epoch == startEpoch && !token.IsCancellationRequested &&
                Config.CheckForUpdates && !HostedByOpsis)
                _ = AutoCheckForUpdatesAsync();
        }
        catch (OperationCanceledException)
        {
            if (pendingUpdateAnnouncementRetry == token) pendingUpdateAnnouncementRetry = null;
        }
    }

    private async Task FirstUpdateCheckAsync(int epoch, CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), token).ConfigureAwait(true);
            if (started && !disposed && startEpoch == epoch) _ = AutoCheckForUpdatesAsync();
        }
        catch (OperationCanceledException) { }
    }

    public string ConfigPath => configPath;

    /// <summary>The folder of the settings file: the catalogue cache of the Opsis family window lives there too.</summary>
    public string DataDirectory => Path.GetDirectoryName(Path.GetFullPath(configPath)) ?? ".";

    // ---- welcome guide and the Opsis family window --------------------------------------------------------

    /// <summary>Where a closing splash shrinks to. The standalone app points it at the settings window's header icon when that is open; otherwise the tray area.</summary>
    public Func<Rectangle>? MinimiseTargetProvider { get; set; }

    private Rectangle MinimiseTargetRect() => (MinimiseTargetProvider ?? MinimiseTarget.Tray)();

    private WelcomeForm? welcome;
    private SuiteForm? suite;

    private static Version CurrentVersion => Version.TryParse(AboutTexts.Version, out var v) ? v : new Version(0, 0);

    /// <summary>First start of a new major/minor version, not switched off, not inside Opsis (Opsis has its own guide).</summary>
    public bool ShouldShowWelcome() => WelcomePolicy.ShouldShow(CurrentVersion, Config.WelcomeSeenVersion, Config.WelcomeDisabled, HostedByOpsis);

    /// <summary>Opens the welcome guide (also from the tray menu). Closing remembers the version; "show the family afterwards" opens the family window once.</summary>
    public void ShowWelcome()
    {
        if (disposed) return;
        if (welcome is { IsDisposed: false }) { welcome.Activate(); return; }
        var form = new WelcomeForm(MinimiseTargetRect) { };
        form.SetDontShowAgain(Config.WelcomeDisabled);
        welcome = form;
        form.FormClosed += (_, _) =>
        {
            welcome = null;
            var v = CurrentVersion;
            var seen = $"{v.Major}.{v.Minor}.0";
            Config.WelcomeSeenVersion = seen;
            Config.WelcomeDisabled = form.DontShowAgain;
            var offer = form.ShowFamilyAfterwards && Config.SuiteOfferedVersion != seen;
            if (offer) Config.SuiteOfferedVersion = seen;
            SaveConfig();
            if (!offer || disposed) return;
            var later = new System.Windows.Forms.Timer { Interval = 350 };
            later.Tick += (_, _) => { later.Stop(); later.Dispose(); ShowSuite(); };
            later.Start();
        };
        form.Show();
        form.Activate();
    }

    /// <summary>Closes the welcome guide the way the user's Esc would (with the shrink animation). For the test switch.</summary>
    public void CloseWelcome() => welcome?.Close();

    /// <summary>Opens the "Opsis family" window (one at a time).</summary>
    public void ShowSuite()
    {
        if (disposed) return;
        if (suite is { IsDisposed: false }) { suite.Activate(); return; }
        var form = new SuiteForm(DataDirectory, MinimiseTargetRect);
        suite = form;
        form.FormClosed += (_, _) => suite = null;
        form.Show();
        form.Activate();
    }

    /// <summary>The headlines loaded for the active category (a copy; UI thread).</summary>
    public IReadOnlyList<NewsItem> RecentNews => allItems.ToList();

    /// <summary>Existing in-memory category snapshots only. No refresh or
    /// additional demand. Used for explicitly requested cross-category digest.</summary>
    internal IReadOnlyList<NewsItem> AvailableNewsForDigest()=>allItems
        .Concat(extraNews.Values.SelectMany(items=>items))
        .Where(n=>n.Kind==NewsItemKind.News).DistinctBy(StoryGrouping.ReportId,StringComparer.Ordinal).Take(5000).ToArray();

    private ActivityTimeline? activityTimeline;
    private IDisposable? activitySubscription;
    private DateTimeOffset lastActivityFlush;
    private const string ActivityCache = "suite-activity-r41";

    private static TimelineEvent ToTimelineEvent(SuiteEvent e) =>
        new(e.Key, e.Title, e.Kind.ToString(), e.At, e.HistoricalYear, e.Origin, e.Url);

    public IReadOnlyList<TimelineEvent> ActivitySnapshot() => activityTimeline?.Snapshot()
        ?? SuiteEventHub.Snapshot().Select(ToTimelineEvent).ToArray();

    private void ReconcileActivityTimeline()
    {
        if (!Config.ArchiveSuiteActivity)
        {
            StopActivityTimeline(save: false);
            // Only our opt-in generated cache; never clear the headline archive or legacy files.
            try { File.Delete(Path.Combine(DataCache.Folder, ActivityCache + ".json")); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return;
        }
        if (!started || activityTimeline is not null) return;
        var journal = new ActivityTimeline();
        if (DataCache.Load<List<TimelineEvent>>(ActivityCache)?.Data is { } saved) journal.Load(saved);
        activityTimeline = journal;
        lastActivityFlush = DateTimeOffset.UtcNow;
        activitySubscription = SuiteEventHub.Subscribe(e => journal.Add(ToTimelineEvent(e)), replay: true);
    }

    private void FlushActivityTimeline(bool force = false)
    {
        if (activityTimeline is not { } journal || !Config.ArchiveSuiteActivity) return;
        var now = DateTimeOffset.UtcNow;
        if (!force && now - lastActivityFlush < TimeSpan.FromMinutes(5)) return;
        lastActivityFlush = now;
        var snapshot = journal.Snapshot();
        if (snapshot.Count > 0) DataCache.Save(ActivityCache, snapshot);
    }

    private void StopActivityTimeline(bool save = true)
    {
        activitySubscription?.Dispose();
        activitySubscription = null;
        if (save) FlushActivityTimeline(force: true);
        activityTimeline = null;
    }

    private NewsArchive? newsArchive;
    /// <summary>N39: the opt-in local headline archive, created only when something asks for it.</summary>
    public NewsArchive Archive => newsArchive ??= new NewsArchive();

    // Settings owns the editable catalog; flush an existing draft before an
    // external analytics action and refresh it only after a successful save.
    internal event Action? BeforeEntityTopicSave;
    internal event Action? EntityTopicSaved;

    internal TopicWatch.EntityAddResult AddEntityTopic(string name)
    {
        BeforeEntityTopicSave?.Invoke();
        var previous=Config.TopicWatches;
        var outcome=TopicWatch.PrepareEntityWatch(previous,name,out var next);
        if(outcome!=TopicWatch.EntityAddResult.Added||next is null)return outcome;
        Config.TopicWatches=next;
        if(!TrySaveConfig()){Config.TopicWatches=previous;return TopicWatch.EntityAddResult.SaveFailed;}
        EntityTopicSaved?.Invoke();
        return outcome;
    }

    public void ShowAnalytics()
    {
        if (disposed) return;
        if (analytics is null || analytics.IsDisposed) analytics = new AnalyticsForm(this);
        analytics.Show();
        analytics.Activate();
    }

    /// <summary>Renders every analytics view with sample headlines to PNG files (test aid; nothing is saved or fetched).</summary>
    public void SnapshotAnalytics(string folder)
    {
        Directory.CreateDirectory(folder);
        var now = DateTimeOffset.Now;
        string[] titles =
        {
            "European Commission proposes new budget for 2027", "European Commission delays the budget vote", "Wildfire spreads near Athens, 5 homes damaged",
            "Wildfire near Athens: 7 homes damaged", "Wildfire in Greece forces evacuations (Reuters)", "Japan markets rise after talks",
            "France and Germany agree on energy plan", "Bank of Japan keeps rates unchanged"
        };
        allItems = Enumerable.Range(0, 24).Select(i => new NewsItem(titles[i % titles.Length] + (i >= titles.Length ? " (update " + i + ")" : ""),
            "https://source" + (i % 4) + ".example/" + i, "Source " + (i % 4 + 1), now.AddMinutes(-17 * i), "Summary text of the sample headline number " + i + ".")).ToList();
        using var form = new AnalyticsForm(this) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 0) };
        form.Show();
        for (var view = 0; view < AnalyticsForm.ViewCount; view++)
        {
            form.ShowView(view);
            Application.DoEvents();
            using var bitmap = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
            bitmap.Save(Path.Combine(folder, $"analytics-{view:00}.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        form.Close();
    }

    private AnalyticsForm? analytics;

    /// <summary>Combined RSS feed health for the opt-in diagnostics window.</summary>
    public IReadOnlyList<FeedHealth> FeedHealth => news.Health();

    /// <summary>Raised when the user right-clicks a bar. The standalone app opens its window, the plugin asks Opsis to show its tab.</summary>
    public event Action? SettingsRequested;

    public TickerHost(string? configPath = null, Func<IntPtr, bool>? hostWindowDetector = null)
        : this(configPath, hostWindowDetector, false, false) { }

    // Hosted context must be known before ApplyConfig can register a standalone
    // hotkey or replace the host's language. Preserve the existing constructor.
    public TickerHost(string? configPath, Func<IntPtr, bool>? hostWindowDetector,
        bool hostedByOpsis, bool languageFollowsHost)
        : this(configPath, hostWindowDetector, hostedByOpsis, languageFollowsHost, null) { }

    public TickerHost(string? configPath, Func<IntPtr, bool>? hostWindowDetector,
        bool hostedByOpsis, bool languageFollowsHost, Action<AppConfig, Action>? earlyStartupHandoff)
    {
        HostedByOpsis = hostedByOpsis;
        LanguageFollowsHost = languageFollowsHost;
        this.configPath = configPath ?? AppConfig.DefaultPath;
        this.hostWindowDetector = hostWindowDetector;
        lifetimeToken = cts.Token;
        OpsisNewsCrawler.Plugin.Abstractions.PluginFeeds.Changed += OnPluginFeedsChanged;
        Config = AppConfig.Load(this.configPath);
        PriceAlertCheckpoint.Restore(this.configPath + ".price-alerts.json", Config.PriceAlerts, DateTimeOffset.UtcNow);
        if (!HostedByOpsis) earlyStartupHandoff?.Invoke(Config, AcknowledgeStartupRegistration);

        State.SetMode(Config.Mode);
        Theme.SetMode(Config.ThemeMode, Config.OpacityPercent / 100.0, Config.ThemeFollowAccent);
        if (!LanguageFollowsHost) Loc.SetLanguage(Config.Language);

        // Cached content and market history are loaded only when selected.
        Window = new TickerWindow(State, hostWindowDetector);
        uiContext = SynchronizationContext.Current;
        WireWindow(Window);
        Window.PlacementEdited += b =>
        {
            Config.CustomX = b.X;
            Config.CustomY = b.Y;
            Config.CustomWidth = b.Width;
            SaveConfig();
            CustomBoundsChanged?.Invoke();
        };

        refreshTimer.Tick += (_, _) =>
        {
            // Visible widgets still need their own data if a foreground application freezes a ticker.
            if (!Window.IsPausedByForeground || newsWidgetUsers > 0 || BreakingWidgetDemand) RequestRefresh("news", () => RefreshAsync(force: false));
        };
        quoteTimer.Tick += (_, _) =>
        {
            // Re-evaluate the interval as the exchange session opens/closes.
            quoteTimer.Interval = CurrentEnergyBudget.RefreshMs(PerformanceProfile.Current.Scaled(GetQuoteRefreshIntervalMilliseconds() / 1000));
            if (!Window.IsPausedByForeground || marketWidgetUsers > 0 || portfolioOpen || analysis is { IsDisposed: false } || Config.PriceAlerts.Any(a => a.Enabled))
                RequestRefresh("quotes", () => RefreshQuotesAsync());
        };
        Loc.Changed += OnLanguageChanged;
        weatherTimer.Tick += (_, _) => RequestRefresh("weather", RefreshWeatherAsync);
        hazardTimer.Tick += (_, _) => RequestRefresh("hazards", RefreshHazardsAsync);
        alertTimer.Tick += (_, _) => RequestRefresh("weather-alerts", CheckWeatherAlertsAsync);
        snoozeTimer.Tick += (_, _) =>
        {
            snoozeTimer.Stop();
            if (disposed || !started || !Config.BarsEnabled) return;
            snoozed = false;
            StartBars();
            SnoozeChanged?.Invoke(false);
        };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
        Window.LiveRequested += ToggleLivePreview;
        breakingTimer.Tick += (_, _) =>
        {
            if (breakingActive && DateTimeOffset.Now > breakingUntil) EndBreaking();
        };

        ApplyConfig();
    }

    private void WireWindow(TickerWindow w)
    {
        w.HiddenByTaskbarChanged += () =>
        {
            var hidden = Window.HiddenByTaskbar || SecondWindow?.HiddenByTaskbar == true;
            if (hidden == taskbarHidden) return;
            taskbarHidden = hidden;
            UpdateMiniWeather();
            ReconcileDemand();
        };
        w.RefreshRequested += () =>
        {
            RequestRefresh("news", () => RefreshAsync(force: false));
            RequestRefresh("quotes", () => RefreshQuotesAsync());
        };
        w.ItemOpened += item =>
        {
            if (item.Kind != NewsItemKind.News) return;
            if (breakingActive)
            {
                // Opening an urgent headline acknowledges the alert: ALL current urgent items are marked as seen and the bar goes back to normal.
                // (Before, the bar stayed red and showed nothing but the other urgent items - e.g. the same story from several sources - until the timeout.)
                // The forecast map URL is shared by many warnings; it is not an article identity.
                readStore.MarkReadMany(breakingItems.Where(i => !IsWeatherNotice(i)).Select(i => i.Url)
                    .Concat(IsWeatherNotice(item) ? Enumerable.Empty<string>() : new[] { item.Url }));
                EndBreaking();
                return;
            }
            if (!IsWeatherNotice(item)) readStore.MarkRead(item.Url);
            if (Config.HideRead && allItems.Count > 0) PushAll();
        };
        w.SettingsRequested += () => SettingsRequested?.Invoke();
        w.WeatherRequested += ShowWeatherMap;
        w.HazardRequested += ShowHazardDetail;
        w.ItemSaveRequested += item =>
        {
            var result = ReadLater.AddDetailed(item);
            w.ShowToast(result switch
            {
                ReadLaterStore.AddResult.Added => Loc.T("msg.savedLater"),
                ReadLaterStore.AddResult.Duplicate => Loc.T("msg.alreadySaved"),
                ReadLaterStore.AddResult.Invalid => Loc.Pick("Μη έγκυρο άρθρο.", "Invalid article."),
                _ => Loc.Pick("Η αποθήκευση απέτυχε.", "Could not save article.")
            });
        };
        w.ItemMarkReadRequested += item =>
        {
            readStore.MarkRead(item.Url);
            if (breakingActive)
            {
                breakingItems.RemoveAll(i => ReadLaterStore.ArticleKey(i.Url)==ReadLaterStore.ArticleKey(item.Url));
                if (breakingItems.Count == 0) EndBreaking();
            }
            if (Config.HideRead) PushAll();
            w.ShowToast(Loc.T("pk.marked.as.read"));
        };
        w.BreakingFeedbackRequested += (item, kind) =>
        {
            switch (kind)
            {
                case BreakingFeedbackKind.NotBreaking: breakingFeedback.Reject(item); break;
                case BreakingFeedbackKind.MuteSource: breakingFeedback.MuteSource(item); break;
                case BreakingFeedbackKind.MuteTopic: breakingFeedback.MuteTopic(item); break;
            }
            breakingFeedback.Save();
            // the urgent state is recomputed at once: the story (or the source) leaves the red bar
            breakingItems.RemoveAll(i => !string.IsNullOrEmpty(i.Url) && (ReadLaterStore.ArticleKey(i.Url)==ReadLaterStore.ArticleKey(item.Url)
                || kind == BreakingFeedbackKind.MuteSource && BreakingEngine.Publisher(i) == BreakingEngine.Publisher(item)));
            if (breakingActive && breakingItems.Count == 0) EndBreaking();
            DetectBreaking(allItems);
            PushAll();
            w.ShowToast(Loc.T("breaking.feedbackSaved"));
        };
        // Every bar has its own speed (and so has the second half of a split bar): the wheel changes only the bar it is turned over.
        w.ScrollSpeedChanged += speed => { SetBarSpeed(w, false, (int)Math.Round(speed)); };
        w.ScrollSpeedBChanged += speed => { SetBarSpeed(w, true, (int)Math.Round(speed)); };
    }

    /// <summary>The two speeds of a bar from the settings (0 = like the main bar).</summary>
    private (int A, int B) SpeedsOf(TickerWindow w)
    {
        int Or(int own) => own > 0 ? own : Config.ScrollSpeed;
        if (ReferenceEquals(w, Window)) return (Config.ScrollSpeed, Config.MainSpeedB);
        if (ReferenceEquals(w, SecondWindow)) return (Or(Config.SecondSpeed), Config.SecondSpeedB);
        if (ReferenceEquals(w, miniWeather)) return (Or(Config.MiniSpeed), Config.MiniSpeedB);
        return (Or(Config.MonitorSpeed), Config.MonitorSpeedB);
    }

    /// <summary>Font, text size and (where the bar is free to have one) height of a bar, from the settings of that bar.</summary>
    private void ApplyTextAndSize(TickerWindow w, TickerPosition position)
    {
        var main = ReferenceEquals(w, Window);
        var second = ReferenceEquals(w, SecondWindow);
        var mini = ReferenceEquals(w, miniWeather);
        var (family, percent) = main ? (Config.MainFontFamily, Config.MainFontPercent)
            : second ? (Config.SecondFontFamily, Config.SecondFontPercent)
            : mini ? (Config.MiniFontFamily, Config.MiniFontPercent)
            : (Config.MonitorFontFamily, Config.MonitorFontPercent);
        w.SetTextStyle(family, percent);
        // The desktop bar has its own height setting; a bar inside the taskbar takes the height of the taskbar.
        if (mini || second || position == TickerPosition.TaskbarIntegrated) return;
        var height = main ? Config.MainBarHeight : Config.MonitorBarHeight;
        w.SetBarHeight(height > 0 ? height : 42);
    }

    private void ApplySpeeds(TickerWindow w)
    {
        var (a, b) = SpeedsOf(w);
        w.ScrollSpeed = a;
        w.ScrollSpeedB = b;
    }

    private void SetBarSpeed(TickerWindow w, bool secondHalf, int value)
    {
        value = AppConfig.CleanSpeed(value);
        if (ReferenceEquals(w, Window)) { if (secondHalf) Config.MainSpeedB = value; else Config.ScrollSpeed = Math.Max(AppConfig.MinScrollSpeed, value); }
        else if (ReferenceEquals(w, SecondWindow)) { if (secondHalf) Config.SecondSpeedB = value; else Config.SecondSpeed = value; }
        else if (ReferenceEquals(w, miniWeather)) { if (secondHalf) Config.MiniSpeedB = value; else Config.MiniSpeed = value; }
        else { if (secondHalf) Config.MonitorSpeedB = value; else Config.MonitorSpeed = value; }
        ApplySpeeds(Window);
        if (SecondWindow is not null) ApplySpeeds(SecondWindow);
        if (miniWeather is not null) ApplySpeeds(miniWeather);
        foreach (var extra in ExtraWindows) ApplySpeeds(extra);
        SaveConfig();
    }

    private void OnLanguageChanged()
    {
        // Texts built from the language (placeholders, quote labels) are rebuilt.
        if (started) RequestRefresh("quotes", () => RefreshQuotesAsync(force: true), latest: true);
        PushAll();
        UpdateMiniWeather();
    }

    /// <summary>Set by the Opsis plugin: the UI language then follows Opsis, not the crawler's own setting.</summary>
    public bool LanguageFollowsHost { get; set; }

    /// <summary>Pushes the values of <see cref="Config"/> into the windows and timers. Does not save.</summary>
    private GlobalHotkey? hotkey;

    /// <summary>Registers or removes the Ctrl+Alt+N hot key that shows / hides the bars.</summary>
    private void UpdateHotkey()
    {
        var want = GlobalHotkey.GlobalKeyboardEnabled && Config.ToggleHotkey && !HostedByOpsis && !disposed;
        if (want && hotkey is null)
        {
            hotkey = new GlobalHotkey();
            hotkey.Pressed += () => SetBarsEnabled(!Config.BarsEnabled);
            if (!hotkey.Register(GlobalHotkey.ModControl | GlobalHotkey.ModAlt, 0x4E))
                Log.Write("Hot key Ctrl+Alt+N could not be registered (another program uses it).");
        }
        else if (!want && hotkey is not null)
        {
            hotkey.Dispose();
            hotkey = null;
        }
    }

    public void ApplyConfig()
    {
        ReconcileActivityTimeline();
        YahooAccess.Enabled = Config.HistoryFromYahoo;
        if (!LanguageFollowsHost) Loc.SetLanguage(Config.Language);
        Theme.SetMode(Config.ThemeMode, Config.OpacityPercent / 100.0, Config.ThemeFollowAccent);
        UpdateHotkey();

        var mainPosition = EffectiveMainPosition;
        ConfigureWindow(Window, mainPosition, main: true);
        Window.ReserveSpace = EffectiveReserveSpace && !HostShellHold;
        Window.SetCustomBounds(GetCustomBounds());
        var integrated = mainPosition == TickerPosition.TaskbarIntegrated;
        Window.ConfigureAppearance(mainPosition,
            integrated ? Config.TaskbarBarBackdrop : Config.BarBackdrop,
            integrated ? Config.TaskbarBarColorMode : Config.BarColorMode,
            integrated ? Config.TaskbarBarCustomColor : Config.BarCustomColor);

        var wantSecond = !HostShellHold && Config.SecondBarEnabled && Config.Position != TickerPosition.TaskbarIntegrated;
        var newSecond = wantSecond && SecondWindow is null;
        if (newSecond)
        {
            SecondWindow = new TickerWindow(State2, hostWindowDetector);
            WireWindow(SecondWindow);
        }
        else if (!wantSecond && SecondWindow is not null)
        {
            SecondWindow.StopTicker();
            SecondWindow.Dispose();
            SecondWindow = null;
        }
        if (SecondWindow is not null)
        {
            ConfigureWindow(SecondWindow, TickerPosition.TaskbarIntegrated, main: false);
            SecondWindow.ReserveSpace = false;
            SecondWindow.ConfigureAppearance(TickerPosition.TaskbarIntegrated, Config.TaskbarBarBackdrop, Config.TaskbarBarColorMode, Config.TaskbarBarCustomColor);
            if (newSecond && BarsOn) SecondWindow.StartTicker();
        }

        SyncMonitorWindows();

        EvaluatePerformance();                      // the setting "Performance" may have changed
        ApplyRefreshIntervals();
        PushAll();
        UpdateLiveIcon();
        if (started)
        {
            ReconcileDemand();
            if (BarsOn) UpdateMiniWeather();
        }
    }

    private int GetQuoteRefreshIntervalMilliseconds() =>
        QuoteRefreshPolicy.GetIntervalSeconds(Config.Watchlist, Config.QuoteRefreshSeconds, DateTimeOffset.Now) * 1000;

    /// <summary>Screens that currently get an extra bar: enabled in the settings, still connected and not the primary one.</summary>
    private IEnumerable<(MonitorBar Cfg, Screen Screen)> WantedMonitors() =>
        Config.MonitorBars.Where(m => m.Enabled)
            .Select(m => (Cfg: m, Screen: Screen.AllScreens.FirstOrDefault(s => string.Equals(s.DeviceName, m.Device, StringComparison.OrdinalIgnoreCase))))
            .Where(x => x.Screen is { Primary: false })
            .Select(x => (x.Cfg, x.Screen!));

    private void SyncMonitorWindows()
    {
        var wanted = WantedMonitors().ToDictionary(x => x.Cfg.Device, StringComparer.OrdinalIgnoreCase);
        foreach (var gone in monitorWindows.Keys.Where(k => !wanted.ContainsKey(k)).ToList())
        {
            var (w, _) = monitorWindows[gone];
            w.StopTicker();
            w.Dispose();
            monitorWindows.Remove(gone);
        }
        foreach (var (device, x) in wanted)
        {
            if (!monitorWindows.TryGetValue(device, out var entry))
            {
                var state = new TickerState();
                state.SetMode(Config.Mode);
                var w = new TickerWindow(state, hostWindowDetector) { TargetScreen = x.Screen };
                WireWindow(w);
                entry = (w, state);
                monitorWindows[device] = entry;
                ConfigureWindow(w, TickerPosition.BottomTaskbar, main: false);
                w.FollowTaskbar = true;
                w.ReserveSpace = false;
                w.SetBackdropStyle(Config.BarBackdrop);
                w.SetBarColor(Config.BarColorMode, Config.BarCustomColor);
                w.SetPosition(TickerPosition.BottomTaskbar);
                if (BarsOn) w.StartTicker();
            }
            else
            {
                entry.Window.TargetScreen = x.Screen; // the screen may have moved or changed size
                ConfigureWindow(entry.Window, TickerPosition.BottomTaskbar, main: false);
                entry.Window.FollowTaskbar = true;
                entry.Window.ReserveSpace = false;
                entry.Window.SetBackdropStyle(Config.BarBackdrop);
                entry.Window.SetBarColor(Config.BarColorMode, Config.BarCustomColor);
                entry.Window.SetPosition(TickerPosition.BottomTaskbar);
            }
        }
    }

    private void OnPowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode != Microsoft.Win32.PowerModes.Resume || disposed) return;
        // The widget-only host may have no visible ticker HWND.
        try
        {
            if (uiContext is not null)
                uiContext.Post(state => { _ = RefreshAfterResumeAsync(TimeSpan.FromSeconds(6)); }, null);
            else if (Window.IsHandleCreated)
                Window.BeginInvoke(new Action(() => _ = RefreshAfterResumeAsync(TimeSpan.FromSeconds(6))));
        }
        catch (InvalidOperationException) { }
    }

    internal bool ResumeRefreshPending => resumeDelay is not null;

    internal async Task RefreshAfterResumeAsync(TimeSpan delay)
    {
        if (disposed || !started || activeServices.Count == 0 || resumeDelay is not null) return;
        using var lease = CancellationTokenSource.CreateLinkedTokenSource(SessionToken);
        resumeDelay = lease;
        var epoch = startEpoch;
        try
        {
            await Task.Delay(delay, lease.Token);
            if (disposed || !started || epoch != startEpoch || lease.IsCancellationRequested) return;
            RequestRefresh("news", () => RefreshAsync(force: true), latest: true);
            RequestRefresh("quotes", () => RefreshQuotesAsync(), latest: true);
            RequestRefresh("weather", RefreshWeatherAsync, latest: true);
            RequestRefresh("hazards", RefreshHazardsAsync, latest: true);
            RequestRefresh("weather-alerts", CheckWeatherAlertsAsync, latest: true);
        }
        catch (OperationCanceledException) when (lease.IsCancellationRequested) { }
        finally { if (ReferenceEquals(resumeDelay, lease)) resumeDelay = null; }
    }

    private void CancelResumeRefresh()
    {
        var old = resumeDelay;
        resumeDelay = null;
        old?.Cancel(); // the awaiting operation owns disposal
    }

    private void OnDisplaysChanged(object? sender, EventArgs e)
    {
        // A monitor was connected, disconnected or rearranged: add, remove and move the extra bars.
        if (disposed || !Window.IsHandleCreated) return;
        try { Window.BeginInvoke(new Action(() => { if (!disposed) { SyncMonitorWindows(); PushAll(); ReconcileDemand(); } })); }
        catch (InvalidOperationException) { }
    }

    private void ConfigureWindow(TickerWindow w, TickerPosition position, bool main)
    {
        w.PauseOnForeground = Config.PauseOnOtherWindow;
        w.FollowTaskbar = Config.FollowTaskbar;
        w.PauseOnHover = Config.PauseOnHover;
        w.ShowPreview = Config.ShowPreview;
        w.ShowIcons = Config.ShowIcons;
        ApplySpeeds(w);
        ApplyTextAndSize(w, position);
        w.TextShadow = Config.TextShadow;
        w.AutoText = !string.Equals(Config.TextColorMode, "fixed", StringComparison.OrdinalIgnoreCase);
        w.SetThemeModeName(Config.ThemeMode);
        w.EdgeFade = Config.EdgeFade;
        w.SetShape(Config.BarShape);
        w.TaskbarAutoDetect = Config.TaskbarAutoDetect;
        w.TaskbarLeftOffset = Config.TaskbarLeftOffset;
        w.TaskbarRightOffset = Config.TaskbarRightOffset;
    }

    /// <summary>The custom strip in screen coordinates; a first-time default sits at the bottom of the primary screen.</summary>
    public Rectangle GetCustomBounds()
    {
        if (Config.CustomWidth >= 200) return new Rectangle(Config.CustomX, Config.CustomY, Config.CustomWidth, 42);
        var wa = (Screen.PrimaryScreen ?? Screen.AllScreens[0]).WorkingArea;
        return new Rectangle(wa.Left + 100, wa.Bottom - 42 - 40, Math.Min(900, wa.Width - 200), 42);
    }

    /// <summary>Stores and applies a custom strip given in screen coordinates (width at least 200).</summary>
    public void SetCustomBounds(int x, int y, int width)
    {
        Config.CustomX = x;
        Config.CustomY = y;
        Config.CustomWidth = Math.Max(200, width);
        Window.SetCustomBounds(GetCustomBounds());
        SaveConfig();
    }

    /// <summary>Lets the user move/resize the strip with the mouse (Custom position only).</summary>
    public void SetPositionEditMode(bool on)
    {
        if (on && Config.Position != TickerPosition.Custom) SetPosition(TickerPosition.Custom);
        Window.SetEditMode(on);
    }

    public bool IsPositionEditMode => Window.IsEditMode;

    /// <summary>Raised after the user dragged/resized the strip with the mouse, so a settings page can refresh its boxes.</summary>
    public event Action? CustomBoundsChanged;

    /// <summary>Set by the Opsis plugin before the first ApplyConfig: Opsis widgets, DeskStrip and DeskZones follow the work area.</summary>
    public bool HostedByOpsis { get; set; }

    /// <summary>Temporary host arbitration; never overwrites the user's saved positioning.</summary>
    public bool HostShellHold { get; private set; }
    public bool HostSafeMode { get; set; }

    public void SetHostShellHold(bool value)
    {
        if (HostShellHold == value || disposed) return;
        HostShellHold = value;
        ApplyConfig(); // recompute window positions, but do not call SaveConfig()
    }

    private TickerPosition EffectiveMainPosition =>
        HostedByOpsis && HostShellHold && Config.Position == TickerPosition.TaskbarIntegrated
            ? TickerPosition.BottomTaskbar : Config.Position;

    public bool EffectiveReserveSpace => !HostShellHold && (Config.ReserveScreenSpace ?? HostedByOpsis);

    public void SaveConfig() => Config.Save(configPath);

    internal void AcknowledgeStartupRegistration() => Config.AcknowledgeStartupRegistration(configPath);

    /// <summary>True only when the settings file was really written (used where a failed save must be rolled back).</summary>
    public bool TrySaveConfig() => Config.TrySave(configPath);

    private bool BarsOn => started && Config.BarsEnabled && !snoozed;

    // ---- performance tier (Low / Balanced / High) -------------------------------------------------------

    private readonly PerformanceController performance = new(HardwareDetector.Detect);
    private readonly System.Windows.Forms.Timer performanceTimer = new() { Interval = 60_000 };
    private PerformanceTier? hostTier;

    /// <summary>What was detected and the tier in use (for the settings page).</summary>
    public PerformanceController Performance => performance;

    /// <summary>Inside Opsis: the tier Opsis reports ("Low" / "Balanced" / "High"); it decides while the setting is Automatic.</summary>
    public void SetHostTier(string? tier)
    {
        hostTier = PerformanceClassifier.ParseTier(tier);
        EvaluatePerformance();
    }

    /// <summary>
    /// One evaluation of the tier (test variable OPSISNEWSCRAWLER_FORCE_TIER, then the setting, then the host, then the detection) and, when it changed,
    /// the new profile applies everywhere at once. Runs at the start, when the settings change and every minute (going up needs two equal readings).
    /// </summary>
    public void EvaluatePerformance()
    {
        if (disposed) return;
        var forced = PerformanceClassifier.ParseTier(Environment.GetEnvironmentVariable("OPSISNEWSCRAWLER_FORCE_TIER"));
        if (performance.Evaluate(PerformanceClassifier.ParseMode(Config.PerformanceMode), hostTier, forced)) ApplyPerformance();
    }

    private void ApplyPerformance()
    {
        var profile = PerformanceProfile.For(performance.Tier);
        PerformanceProfile.Current = profile;
        TickerWindow.LowPower = profile.Tier == PerformanceTier.Low;
        TickerWindow.RaisePerformanceChanged();
        ApplyRefreshIntervals();
        Log.Write($"Performance tier: {profile.Tier} ({performance.Reason}); specs: {(performance.Specs is { } s ? $"{s.LogicalCores} processors, {s.RamGb} GB, GPU {s.HasGpu}, battery {s.OnBattery}, saver {s.BatterySaver}" : "not measured")}");
        PerformanceChanged?.Invoke();
    }

    /// <summary>Raised on the UI thread after the tier changed (the settings page shows the new one).</summary>
    public event Action? PerformanceChanged;

    /// <summary>The timers of the refreshes follow the user's intervals times the factor of the tier (2 on a low PC, 1 otherwise).</summary>
    public EnergyRefreshBudget CurrentEnergyBudget =>
        EnergyRefreshBudget.For(performance.Specs, Config.NetworkCostMode == "metered", PerformanceProfile.Current.Tier);

    private void ApplyRefreshIntervals()
    {
        var p = PerformanceProfile.Current;
        var budget = CurrentEnergyBudget;
        refreshTimer.Interval = budget.RefreshMs(p.Scaled(Config.RefreshIntervalSeconds));
        quoteTimer.Interval = budget.RefreshMs(p.Scaled(GetQuoteRefreshIntervalMilliseconds() / 1000));
        // Weather has a fixed owner-selected cadence; demand and provider backoff still apply.
        weatherTimer.Interval = WeatherService.RefreshIntervalMinutes * 60 * 1000;
        hazardTimer.Interval = budget.RefreshMs(p.Scaled(Math.Max(1, Config.HazardRefreshMinutes) * 60));
    }

    public void Start()
    {
        if (disposed || started) return;
        // In Safe Mode the Opsis host must not activate a Crawler bar.
        if (HostedByOpsis && HostSafeMode) return;
        started = true;
        ReconcileActivityTimeline();
        unchecked { startEpoch++; }
        sessionCts = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
        EvaluatePerformance();
        FamilyFeedBridge.Sync();
        performanceTimer.Tick -= OnPerformanceTimer;
        performanceTimer.Tick += OnPerformanceTimer;
        performanceTimer.Start();
        PushAll();
        if (Config.BarsEnabled) StartBars();
        else ReconcileDemand();
        // Widgets without ticker bars can still request one existing RSS category
        // only while their News widget is visible.
        if (newsWidgetUsers > 0) NewsWidgetCategoryChanged();
        updateTimer.Tick -= OnUpdateTimer;
        updateTimer.Tick += OnUpdateTimer;
    }

    private void OnUpdateTimer(object? sender, EventArgs e) => _ = AutoCheckForUpdatesAsync();

    private void OnPerformanceTimer(object? sender, EventArgs e) => OnMinuteTick();

    /// <summary>The one slow tick the host already has (60 s): performance tier and the family feed file (a stat and, only when it changed, a small read).</summary>
    private void OnMinuteTick()
    {
        if (disposed || !started) return;
        // A failed maintenance action must not suppress the other independent
        // periodic operations or escape into the shared Opsis UI message loop.
        RunMaintenance("news retention", () =>
        {
            PruneExtraCategories();
            var urls = Config.Categories.SelectMany(c => c.Feeds).Select(f => f.Url).ToArray();
            news.RetainSources(urls);
        });
        RunMaintenance("market save", () => quoteService?.Store.SaveIfDue());
        RunMaintenance("suite activity save", () => FlushActivityTimeline());
        RunMaintenance("performance", EvaluatePerformance);
        RunMaintenance("family feed", () => FamilyFeedBridge.Sync());
        RunMaintenance("weather warning expiry", ClearObsoleteWeatherWarning);
        RunMaintenance("weather presentation age", ReconcileWeatherPresentationAge);
    }

    private static void RunMaintenance(string operation, Action action)
    {
        try { action(); }
        catch (Exception ex) { Log.Write($"Periodic maintenance {operation}: {ex.GetType().Name}: {ex.Message}"); }
    }

    private void StartBars()
    {
        // Restore current content before the first visible frame, including after hidden settings imports.
        PushAll();
        UpdateLiveIcon();
        Window.StartTicker();
        SecondWindow?.StartTicker();
        foreach (var extra in ExtraWindows) extra.StartTicker();
        ReconcileDemand();
        UpdateMiniWeather();
        AnnounceCurrentWeatherWarnings();
    }

    private void StopBars()
    {
        breakingTimer.Stop();
        // Closing the strips must not leave the old red state latched on reopen.
        EndBreaking();
        CloseLivePreview();
        weatherMap?.Close();
        weatherMap = null;
        hazardDetail?.Close();
        hazardDetail = null;
        refreshTimer.Stop();
        quoteTimer.Stop();
        weatherTimer.Stop();
        hazardTimer.Stop();
        alertTimer.Stop();
        Window.StopTicker();
        SecondWindow?.StopTicker();
        foreach (var extra in ExtraWindows) extra.StopTicker();
        UpdateMiniWeather(); // BarsOn is false now: the small bar goes away too
        ReconcileDemand();
    }

    /// <summary>Raised after the master switch changed (tray menu and settings keep their check marks in step).</summary>
    public event Action? BarsEnabledChanged;

    /// <summary>Raised when a temporary snooze starts or ends.</summary>
    public event Action<bool>? SnoozeChanged;

    /// <summary>Temporarily hides all bars without changing the saved enabled setting.</summary>
    public void SnoozeBars(TimeSpan duration)
    {
        if (disposed || !started || !Config.BarsEnabled) return;
        var milliseconds = (int)Math.Clamp(duration.TotalMilliseconds, 1000, 60 * 60 * 1000);
        snoozeTimer.Stop();
        snoozeTimer.Interval = milliseconds;
        snoozed = true;
        StopBars();
        snoozeTimer.Start();
        SnoozeChanged?.Invoke(true);
    }

    /// <summary>Cancels a temporary snooze and restores the bars if they are enabled.</summary>
    public void CancelSnooze()
    {
        if (!snoozed) return;
        snoozeTimer.Stop();
        snoozed = false;
        if (started && Config.BarsEnabled) StartBars();
        SnoozeChanged?.Invoke(false);
    }

    /// <summary>Turns every bar on or off, independently of visible widgets and other active consumers.</summary>
    public void SetBarsEnabled(bool on)
    {
        if (Config.BarsEnabled == on) return;
        Config.BarsEnabled = on;
        var wasSnoozed = snoozed;
        snoozeTimer.Stop();
        snoozed = false;
        if (wasSnoozed) SnoozeChanged?.Invoke(false);
        SaveConfig();
        if (started)
        {
            if (on) StartBars(); else StopBars();
        }
        BarsEnabledChanged?.Invoke();
    }

    public void Stop()
    {
        if (disposed) return;
        // A stopped host can still have windows opened through settings.
        // Cleanup is idempotent and must close those as well.
        started = false;
        UpdateLiveIcon();
        CloseStandaloneWidgets();
        StopActivityTimeline();
        CancelResumeRefresh();
        CancelHistoryBackfill();
        pendingForced = false;
        unchecked { startEpoch++; }
        var oldSession = sessionCts;
        sessionCts = null;
        oldSession?.Cancel();
        oldSession?.Dispose();
        suiteDispatcher?.Dispose();
        suiteDispatcher = null;
        // Plugin unload must stop *all* periodic work, not just the visible news bars.
        performanceTimer.Stop();
        updateTimer.Stop();
        snoozeTimer.Stop();
        snoozed = false;
        StopBars(); // includes the Mini Weather window
        portfolio?.Close();
        portfolio = null;
        portfolioOpen = false;
        analytics?.Close();
        analytics = null;
        analysis?.Close();
        analysis = null;
        CloseLivePreview();
        weatherMap?.Close();
        weatherMap = null;
        hazardDetail?.Close();
        hazardDetail = null;
        quoteService?.Store.Save();
        newsArchive?.Flush(DateTimeOffset.UtcNow);
    }

    /// <summary>True while the bars are paused from the tray menu (the scrolling stands still).</summary>
    public bool Paused { get; private set; }

    /// <summary>Raised after <see cref="Pause"/> or <see cref="Resume"/>.</summary>
    public event Action? PausedChanged;

    public void Pause()
    {
        Paused = true;
        PausedChanged?.Invoke();
        Window.PauseTicker();
        SecondWindow?.PauseTicker();
        foreach (var extra in ExtraWindows) extra.PauseTicker();
    }

    public void Resume()
    {
        Paused = false;
        PausedChanged?.Invoke();
        Window.ResumeTicker();
        SecondWindow?.ResumeTicker();
        foreach (var extra in ExtraWindows) extra.ResumeTicker();
    }

    public void Refresh()
    {
        if (disposed || !started) return;
        RequestRefresh("news", () => RefreshAsync(force: true), latest: true);
        quoteService?.ResetBackoff();
        RequestRefresh("quotes", () => RefreshQuotesAsync(force: true), latest: true);
    }

    public void SetMode(TickerMode mode) => SetCategory(mode.ToString());

    /// <summary>Shows another category (built-in mode name or user category id). Unknown ids are ignored.</summary>
    public void SetCategory(string id)
    {
        var cat = Config.FindCategory(id);
        if (cat is null || string.Equals(Config.ActiveCategory, cat.Id, StringComparison.OrdinalIgnoreCase)) return;
        Config.ActiveCategory = cat.Id;
        if (Enum.TryParse<TickerMode>(cat.Id, true, out var mode))
        {
            Config.Mode = mode;
            State.SetMode(mode);
        }
        SaveConfig();
        ReloadNews();
    }

    /// <summary>Call after the feed list of the active category was edited: fetch again from the start.</summary>
    public void ReloadNews()
    {
        // Even when the category ID stays the same, feed edits must invalidate
        // the in-flight generation before it can publish its old source list.
        if (activeServices.Remove("news", out var oldNews)) { oldNews.Cancel(); oldNews.Dispose(); }
        pendingForced = false;
        breakingWidgetItems = Array.Empty<NewsItem>();
        extraNews.Clear();extraNewsAt.Clear();extraNewsFailed.Clear();extraNewsPartial.Clear();newsWidgetFetchAttempt.Clear();
        // A different set of news: start from the beginning.
        State.SetScrollOffset(0);
        State2.SetScrollOffset(0);
        allItems = new();
        newsFailedFeeds=new();
        newsPartial=false;
        hasRealItems=false;
        newsDataAt = null;
        if (NeedsActiveNews) LoadCachedNews();
        ReconcileDemand();
        NewsWidgetUpdated?.Invoke();
        PushAll();
    }

    public void SetPosition(TickerPosition position)
    {
        Config.Position = position;
        if (position == TickerPosition.TaskbarIntegrated) Config.SecondBarEnabled = false;
        ApplyConfig();
        SaveConfig();
    }

    // ---- what the bars show ---------------------------------------------------------------

    /// <summary>What every bar that is on shows right now (main, second, monitors, desktop bar).</summary>
    private IEnumerable<BarSlots> AllBarSlots()
    {
        if (!BarsOn) yield break;
        yield return Config.MainSlots();
        if (SecondWindow is not null) yield return Config.SecondSlots();
        foreach (var (cfg, _) in WantedMonitors()) yield return cfg.Slots();
        if (MiniWanted) yield return Config.MiniSlots();
    }

    private bool taskbarHidden;   // a bar inside the auto-hiding taskbar is hidden right now

    /// <summary>Test switch (--test-taskbar-hidden): behaves as if the auto-hiding taskbar and the bar inside it were hidden.</summary>
    public void SimulateTaskbarHidden(bool hidden)
    {
        taskbarHidden = hidden;
        UpdateMiniWeather();
        ReconcileDemand();
    }
    private bool MiniWanted => Config.MiniWeatherEnabled || (Config.MiniWhenTaskbarHidden && taskbarHidden);

    private bool Needs(SlotKind kind) => AllBarSlots().Any(slots => slots.Has(kind));
    private bool NeedsNews => Needs(SlotKind.News) || newsWidgetUsers > 0 || BreakingWidgetDemand;
    private bool NeedsActiveNews => BreakingWidgetDemand || NewsWidgetActiveCategory || AllBarSlots().SelectMany(s => s.All())
        .Any(s => s.Kind == SlotKind.News && IsActiveCategory(s.Category));
    private bool NeedsStocks => Needs(SlotKind.Stocks) || marketWidgetUsers > 0 ||
        portfolioOpen || analysis is { IsDisposed: false } ||
        (BarsOn && Config.PriceAlerts.Any(a => a.Enabled));
    private bool NeedsWeatherAlerts => (BarsOn || BreakingWidgetDemand) && Config.WeatherAlertsEnabled && Config.BreakingEnabled;

    private readonly Dictionary<string, CancellationTokenSource> activeServices = new(StringComparer.Ordinal);
    private string newsDemandSignature = "";
    private bool reconcilingDemand;

    private void RequestRefresh(string key, Func<Task> work, bool latest = false)
    {
        if (disposed || !started || !activeServices.TryGetValue(key, out var lease)) return;
        if (latest) refreshScheduler.RunLatest(key, work, lease.Token);
        else refreshScheduler.TryRun(key, work, lease.Token);
    }
    private CancellationToken DemandToken(string key) =>
        activeServices.TryGetValue(key, out var source) ? source.Token : SessionToken;

    // One owner for refresh timers. No separate daemon and no dormant timer wakeups.
    private void ReconcileDemand()
    {
        if (disposed || reconcilingDemand) return;
        reconcilingDemand = true;
        try { ReconcileDemandCore(); }
        finally { reconcilingDemand = false; }
    }

    private void ReconcileDemandCore()
    {
        if (!started || !BreakingWidgetDemand) breakingWidgetItems = Array.Empty<NewsItem>();
        // Category-only widgets must not fetch the unrelated primary category.
        var signature = started && NeedsNews
            ? (NeedsActiveNews ? Config.ActiveCategory : "") + "|" + string.Join("|", ExtraNewsCategories().OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            : "";
        if (!string.Equals(signature, newsDemandSignature, StringComparison.OrdinalIgnoreCase))
        {
            newsDemandSignature = signature;
            breakingWidgetItems = Array.Empty<NewsItem>();
            if (activeServices.Remove("news", out var previous)) { previous.Cancel(); previous.Dispose(); }
            PruneExtraCategories();
        }
        void Sync(string key, System.Windows.Forms.Timer timer, bool wanted, Func<Task> refresh)
        {
            wanted &= started;
            if (!wanted)
            {
                timer.Stop();
                if (activeServices.Remove(key, out var old)) { old.Cancel(); old.Dispose(); }
                return;
            }
            if (activeServices.ContainsKey(key)) { if (!timer.Enabled) timer.Start(); return; }
            var lease = CancellationTokenSource.CreateLinkedTokenSource(SessionToken);
            activeServices[key] = lease;
            timer.Start();
            if (key == "news" && NeedsActiveNews && !hasRealItems) LoadCachedNews();
            if (key == "weather" && !hasWeather) LoadCachedWeather();
            if (key is "news" or "weather" && BarsOn) PushAll();
            refreshScheduler.RunLatest(key, refresh, lease.Token);
        }
        Sync("news", refreshTimer, NeedsNews, () => RefreshAsync(force: true));
        Sync("quotes", quoteTimer, NeedsStocks, () => RefreshQuotesAsync());
        Sync("weather", weatherTimer, NeedsWeather, RefreshWeatherAsync);
        Sync("hazards", hazardTimer, NeedsHazards, RefreshHazardsAsync);
        ClearObsoleteWeatherWarning();
        Sync("weather-alerts", alertTimer, NeedsWeatherAlerts, CheckWeatherAlertsAsync);
        if (activeServices.Count == 0) CancelResumeRefresh();
        if (!started || !NeedsStocks || !Config.HistoryFromYahoo) CancelHistoryBackfill();
        breakingTimer.Enabled = started && BarsOn && (Config.BreakingEnabled || Config.PriceAlerts.Any(a => a.Enabled));
        if (started && Config.CheckForUpdates)
        {
            if (updateLease is null)
            {
                updateLease = CancellationTokenSource.CreateLinkedTokenSource(SessionToken);
                updateTimer.Start();
                _ = FirstUpdateCheckAsync(startEpoch, updateLease.Token);
            }
        }
        else
        {
            updateTimer.Stop();
            updateLease?.Cancel();
            updateLease?.Dispose();
            updateLease = null;
        }
    }

    internal string[] ActiveRefreshServices => activeServices.Keys.OrderBy(k => k).ToArray();
    internal bool MarketStoreInitialized => quoteService is not null;
    internal bool AutomaticUpdatesActive => updateLease is not null;
    internal bool HasActiveRefreshTimers => refreshTimer.Enabled || quoteTimer.Enabled || weatherTimer.Enabled || hazardTimer.Enabled || alertTimer.Enabled;

    private bool IsActiveCategory(string? id) => string.IsNullOrWhiteSpace(id) || string.Equals(id, Config.ActiveCategory, StringComparison.OrdinalIgnoreCase);

    /// <summary>The existing category RSS provider is shared by bars and
    /// visible News widgets. No separate feed engine or background daemon.</summary>
    private List<string> ExtraNewsCategories()
    {
        var categories = AllBarSlots().SelectMany(slots => slots.All())
            .Where(slot => slot.Kind == SlotKind.News && !IsActiveCategory(slot.Category))
            .Select(slot => slot.Category!).ToList();
        var widgetCategory = WidgetStudio.Resolve(Config.WidgetProfiles, "news").NewsCategoryId;
        if (newsWidgetUsers > 0 && widgetCategory.Length > 0 &&
            Config.FindCategory(widgetCategory) is not null && !IsActiveCategory(widgetCategory))
            categories.Add(widgetCategory);
        return categories.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private IReadOnlyList<NewsItem> NewsWidgetSnapshot()
    {
        var profile = WidgetStudio.Resolve(Config.WidgetProfiles, "news");
        var category = profile.NewsCategoryId;
        // Match original article content before applying local notification labels.
        // Provider notices are UI status, never keyword-match candidates or articles.
        IReadOnlyList<NewsItem> source;
        NewsItem? notice;
        if(category.Length==0||IsActiveCategory(category)||Config.FindCategory(category) is null)
        {
            source=allItems;
            notice=Notice(newsFailedFeeds,newsDataAt,newsPartial);
        }
        else
        {
            source=LoadCategoryNews(category);
            notice=CategoryNewsNotice(category);
        }
        var rows=RssNewsProvider.FilterAndOrder(source,Config.NewsMaxAgeHours,Config.NewsSortNewestFirst,DateTimeOffset.UtcNow);
        var selected=WidgetStudio.FilterNews(rows,Config.TopicWatches,profile);
        return WithNotice(notice,ApplyTopicAlertLabels(selected));
    }

    /// <summary>Called only on UI thread when the already-registered News
    /// widget becomes visible or hidden. Refresh uses the existing provider.</summary>
    public void SetNewsWidgetVisible(bool visible)
    {
        if (disposed) return;
        newsWidgetUsers = visible ? Math.Min(64, newsWidgetUsers + 1)
            : Math.Max(0, newsWidgetUsers - 1);
        ReconcileDemand();
        if (visible && newsWidgetUsers == 1) NewsWidgetCategoryChanged();
    }

    public void SetWidgetVisible(string kind, bool visible)
    {
        if (disposed) return;
        if (kind == "news") { SetNewsWidgetVisible(visible); return; }
        if (kind == "markets") marketWidgetUsers = Math.Clamp(marketWidgetUsers + (visible ? 1 : -1), 0, 64);
        else if (kind == "weather") weatherWidgetUsers = Math.Clamp(weatherWidgetUsers + (visible ? 1 : -1), 0, 64);
        else if (kind == "breaking") breakingWidgetUsers = Math.Clamp(breakingWidgetUsers + (visible ? 1 : -1), 0, 64);
        else return;
        ReconcileDemand();
        if (kind == "breaking" && visible && started && BreakingWidgetDemand && hasRealItems)
            DetectBreaking(allItems, widgetOnly: true);
    }

    public void NewsWidgetCategoryChanged()
    {
        if (disposed || !started || newsWidgetUsers == 0) return;
        ReconcileDemand();
        var category = WidgetStudio.Resolve(Config.WidgetProfiles, "news").NewsCategoryId;
        if (category.Length == 0 || Config.FindCategory(category) is null ||
            IsActiveCategory(category)) return;
        if (refreshingExtra) return; // do not count a discarded overlapping attempt
        // The visible widget reuses its existing 30s paint timer, but its RSS
        // network refresh is throttled to at least two minutes. Hidden widgets
        // cannot start network refreshes; no second always-running scheduler.
        var now = DateTimeOffset.UtcNow;
        var minGap = TimeSpan.FromSeconds(Math.Max(120, Config.RefreshIntervalSeconds));
        if (newsWidgetFetchAttempt.TryGetValue(category, out var attempted) &&
            now - attempted < minGap) return;
        if (extraNewsAt.TryGetValue(category, out var lastFetched) &&
            now - lastFetched.ToUniversalTime() < minGap) return;
        newsWidgetFetchAttempt[category] = now;
        RequestRefresh("news", () => RefreshAsync(force: false));
    }

    // ---- no internet / a provider is down: the last stored data plus a message ----------------

    private static bool InternetAvailable()
    {
        try { return System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable(); }
        catch (Exception ex) when (ex is System.Net.NetworkInformation.NetworkInformationException or InvalidOperationException) { return true; }
    }

    /// <summary>A scrolling warning: no internet, or which provider does not answer, and the time of the data still shown.</summary>
    private static NewsItem? Notice(IReadOnlyCollection<string> failedProviders,DateTimeOffset? dataAt,bool partial=false)
    {
        if (failedProviders.Count == 0) return null;
        var head = InternetAvailable() ? Loc.T("net.providerDown", string.Join(", ", failedProviders)) : Loc.T("net.offline");
        // Mixed validated/retained feeds are not an entirely stored snapshot.
        if(partial)return Placeholder(head);
        var tail=dataAt is { } at?Loc.T("net.showingStored",at.ToLocalTime().ToString("dd/MM/yyyy HH:mm")):Loc.T("net.noStored");
        return Placeholder(head + " — " + tail);
    }

    private static IReadOnlyList<NewsItem> WithNotice(NewsItem? notice, IReadOnlyList<NewsItem> items) =>
        notice is null ? items : new[] { notice }.Concat(items).ToList();

    private void LoadCachedNews()
    {
        var cached = DataCache.Load<List<NewsItem>>("news-" + Config.ActiveCategory);
        if(cached?.Data is not { } items)return;
        allItems=items;
        newsDataAt=cached.At;
        hasRealItems=true;
    }

    private void LoadCachedWeather()
    {
        var cached = DataCache.Load<List<WeatherReading>>("weather");
        if (cached?.Data is not { Count: > 0 } readings) return;
        weatherReadings = readings;
        retainedWeatherCities = readings.Select(r => r.CityId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        weatherDataAt = readings.Max(r => r.At);
        hasWeather = true;
    }

    private IReadOnlyList<NewsItem> NewsForDisplay() =>
        WithNotice(Notice(newsFailedFeeds,newsDataAt,newsPartial),NewsItemsOnly());

    private IReadOnlyList<NewsItem> NewsItemsOnly() => FilterNews(allItems, hasRealItems);

    private IReadOnlyList<NewsItem> FilterNews(List<NewsItem> source, bool hasReal)
    {
        if (source.Count == 0)
            return new[] { Placeholder(hasReal ? Loc.T("ph.newsUnavailable") : Loc.T("ph.loadingNews")) };
        var current=RssNewsProvider.FilterAndOrder(source,Config.NewsMaxAgeHours,Config.NewsSortNewestFirst,DateTimeOffset.UtcNow);
        IReadOnlyList<NewsItem> candidates=NewsKeywordFilter.Filter(current.ToList(),Config.MutedNewsKeywords);
        if (Config.StockNewsOnly) candidates = StockNewsFilter.Filter(candidates, Config.Watchlist);
        var visible = Config.HideRead ? candidates.Where(i => !readStore.IsRead(i.Url)).ToList() : candidates.ToList();
        if(visible.Count>0)return ApplyTopicAlertLabels(visible);
        if (Config.StockNewsOnly && candidates.Count == 0)
            return new[] { Placeholder(Loc.T("pk.no.stories.matched.your")) };
        return new[] { Placeholder(Loc.T("ph.allRead")) };
    }

    // Short-lived presentation only; the existing ReadStore is the sole
    // persistent acknowledgement owner. Never mark the actual article read.
    private readonly Dictionary<string,(DateTimeOffset Until,string[] Topics)> topicAlertLabels=new(StringComparer.Ordinal);

    private void NotifyTopicMatches(IEnumerable<NewsItem> items)
    {
        var now=DateTimeOffset.UtcNow;
        foreach(var key in topicAlertLabels.Where(p=>p.Value.Until<=now).Select(p=>p.Key).ToArray())
            topicAlertLabels.Remove(key);
        if(!Config.TopicWatches.Any(t=>t.Enabled&&t.Notify))return;
        var candidates=NewsKeywordFilter.Filter(items.ToList(),Config.MutedNewsKeywords);
        if(Config.StockNewsOnly)candidates=StockNewsFilter.Filter(candidates,Config.Watchlist);
        var matches=TopicMatcher.NewAlerts(candidates.Where(i=>!readStore.IsRead(i.Url)),Config.TopicWatches,
            now,TimeSpan.FromHours(Math.Clamp(Config.NewsMaxAgeHours,1,24)),readStore.IsRead);
        if(matches.Count==0)return;
        readStore.MarkReadMany(matches.Select(m=>m.Key));
        foreach(var match in matches)
        {
            var id=StoryGrouping.ReportId(match.Item);
            if(topicAlertLabels.Count>=128&&!topicAlertLabels.ContainsKey(id))
                topicAlertLabels.Remove(topicAlertLabels.OrderBy(p=>p.Value.Until).First().Key);
            topicAlertLabels[id]=(now.AddMinutes(10),match.TopicNames.ToArray());
            // Ordinary News event, never Breaking; source article and its
            // original publication time remain unchanged.
            PublishSuiteEvent(new SuiteEvent(SuiteEventKind.News,"crawler",match.Key,
                Loc.T("settingsR5.topicNotify")+" · "+string.Join(", ",match.TopicNames)+" — "+match.Item.Title,
                match.Item.PublishedAt,match.Item.Url,match.Item.Source));
        }
        NewsWidgetUpdated?.Invoke();
    }

    private IReadOnlyList<NewsItem> ApplyTopicAlertLabels(IReadOnlyList<NewsItem> items)
    {
        if(topicAlertLabels.Count==0)return items;
        var enabled=Config.TopicWatches.Where(t=>t.Enabled&&t.Notify).Select(t=>t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(enabled.Count==0)return items;
        var now=DateTimeOffset.UtcNow;
        return items.Select(i=>
        {
            if(i.Kind!=NewsItemKind.News||!topicAlertLabels.TryGetValue(StoryGrouping.ReportId(i),out var label)||label.Until<=now)return i;
            var names=label.Topics.Where(enabled.Contains).ToArray();
            return names.Length==0?i:i with{Title=Loc.T("settingsR5.topicNotify")+" · "+string.Join(", ",names)+" — "+i.Title};
        }).ToArray();
    }

    // News of categories that are not the active one (shown in a bar or in one half of a split bar).
    private readonly Dictionary<string, List<NewsItem>> extraNews = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> extraNewsAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,List<string>> extraNewsFailed=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,bool> extraNewsPartial=new(StringComparer.OrdinalIgnoreCase);
    private bool refreshingExtra;

    private void PruneExtraCategories()
    {
        var keep = ExtraNewsCategories().ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in extraNews.Keys.Concat(extraNewsAt.Keys).Concat(extraNewsFailed.Keys).Concat(newsWidgetFetchAttempt.Keys)
                     .Distinct(StringComparer.OrdinalIgnoreCase).Where(k => !keep.Contains(k)).ToArray())
        {
            extraNews.Remove(key);extraNewsAt.Remove(key);extraNewsFailed.Remove(key);extraNewsPartial.Remove(key);newsWidgetFetchAttempt.Remove(key);
        }
    }

    private List<NewsItem> LoadCategoryNews(string id)
    {
        if (!extraNews.TryGetValue(id, out var items))
        {
            // First time: the stored copy of the last run, if any.
            var cached = DataCache.Load<List<NewsItem>>("news-" + id);
            items = cached?.Data ?? new List<NewsItem>();
            extraNews[id] = items;
            if(cached is not null)extraNewsAt[id]=cached.At;
        }
        return items;
    }

    private NewsItem? CategoryNewsNotice(string id)
    {
        var failed=extraNewsFailed.TryGetValue(id,out var f)?f:new List<string>();
        DateTimeOffset? at=extraNewsAt.TryGetValue(id,out var t)?t:null;
        return Notice(failed,at,extraNewsPartial.GetValueOrDefault(id));
    }

    private IReadOnlyList<NewsItem> CategoryNewsForDisplay(string id)
    {
        var items=LoadCategoryNews(id);
        return WithNotice(CategoryNewsNotice(id),FilterNews(items,items.Count>0));
    }

    /// <summary>Fetches the categories of <see cref="ExtraNewsCategories"/>, one after the other, and keeps (and stores) the last good result of each.</summary>
    private IReadOnlyList<NewsItem> StocksForDisplay()
    {
        if (quoteService is null) return new[] { Placeholder(Loc.T("ph.loadingQuotes")) };
        var failed = quotes.LastFailed.Select(QuoteService.ProviderName).Distinct().ToList();
        var storedAt = quotes.StaleSources.Count > 0 ? quotes.StaleSources.Values.Min() : (DateTimeOffset?)null;
        var notice = Notice(failed, storedAt);
        if (stockItems.Count > 0) return WithNotice(notice, stockItems);
        return new[] { notice ?? Placeholder(hasQuotes ? Loc.T("ph.quotesUnavailable") : Loc.T("ph.loadingQuotes")) };
    }

    private static NewsItem Placeholder(string text) => new(text, "", Loc.T("app.name"), DateTimeOffset.Now);

    /// <summary>Puts the current news / quotes into every bar, keeping the scroll positions.</summary>
    private void PushAll()
    {
        if (disposed) return;
        // A stopped/hidden main strip should not rebuild layouts or request icons.
        if (started && !BarsOn) return;
        if (breakingActive && breakingItems.Count > 0)
        {
            // Urgent headlines take over the main bar until they are read or time out.
            Window.SetSplit(false);
            // Alerts that have no article (severe weather, price limits) cannot be "read": the normal news keeps scrolling after them,
            // so the bar never looks frozen. A click on an alert dismisses it.
            var urgent = breakingItems.Any(i => !string.IsNullOrEmpty(i.Url))
                ? (IEnumerable<NewsItem>)breakingItems
                : breakingItems.Concat(ItemsFor(Config.MainSlots().A));
            Window.SetItems(urgent, State.ScrollOffset, keepPlace: false);   // urgent headlines start where the pixels are, so they are seen
        }
        else
        {
            PushTo(Window, State, Config.MainSlots());
        }
        if (SecondWindow is not null) PushTo(SecondWindow, State2, Config.SecondSlots());
        foreach (var (cfg, _) in WantedMonitors())
            if (monitorWindows.TryGetValue(cfg.Device, out var extra)) PushTo(extra.Window, extra.State, cfg.Slots());
        if (miniWeather is not null) PushTo(miniWeather, miniState, Config.MiniSlots());
    }

    private void PushTo(TickerWindow w, TickerState st, BarSlots slots)
    {
        if (slots.B is not { } second)
        {
            w.SetSplit(false);
            w.SetItems(ItemsFor(slots.A), st.ScrollOffset);
            return;
        }
        w.SetSplit(true);
        w.SetItems(ItemsFor(slots.A), st.ScrollOffset);
        w.SetItemsB(ItemsFor(second), st.ScrollOffsetB);
    }

    private IReadOnlyList<NewsItem> ItemsFor(BarSlot slot) => slot.Kind switch
    {
        SlotKind.Stocks => StocksForDisplay(),
        SlotKind.Weather => WeatherForDisplay(),
        SlotKind.Hazards => HazardsForDisplay(),
        SlotKind.Feed => PluginFeedForDisplay(slot.Category),
        _ => IsActiveCategory(slot.Category) ? NewsForDisplay() : CategoryNewsForDisplay(slot.Category!)
    };

    /// <summary>Forgets which articles were read; they show up in the strip again.</summary>
    public void ResetReadList()
    {
        readStore.Clear();
        if (allItems.Count > 0) PushAll();
    }

    // ---- breaking news and the live preview ----------------------------------------------

    private bool HasLive => Config.LiveFeeds.Any(f => f.Enabled && Breaking.ToPlayableUrl(f.Url) is not null);

    /// <summary>Current in-memory breaking headline used for offline selection of
    /// user-supplied live feeds in the P1 Settings preview. Never starts playback.</summary>
    public string BreakingVideoContext => breakingVideoContext ?? "";

    private IReadOnlyList<BreakingAssessment> breakingEvidence = Array.Empty<BreakingAssessment>();

    /// <summary>Latest local ranking evidence for the P1 read-only inspector.
    /// This is NOT a fact-check or an assertion of story authenticity.</summary>
    public IReadOnlyList<BreakingAssessment> BreakingEvidence => breakingEvidence;

    /// <summary>The settings button "forget my choices": the muted sources / topics and the "not breaking" answers are cleared.</summary>
    public void ForgetBreakingFeedback()
    {
        breakingFeedback.Clear();
        breakingFeedback.Save();
    }

    /// <summary>Finds new urgent headlines; the first time one is seen the intro plays and the bar turns red.</summary>
    private IReadOnlyList<NewsItem> BreakingWidgetSnapshot()
    {
        if (!started || !Config.BreakingEnabled) return Array.Empty<NewsItem>();
        var cutoff = DateTimeOffset.UtcNow.AddMinutes(-Config.BreakingMaxAgeMinutes);
        return (HasCurrentWeatherWarning ? weatherAlertItems : Enumerable.Empty<NewsItem>())
            .Concat(breakingWidgetItems.Where(i => i.PublishedAt >= cutoff && !readStore.IsRead(i.Url)))
            .Concat(BarsOn && breakingActive ? breakingItems : Enumerable.Empty<NewsItem>())
            .DistinctBy(i => (i.Title, i.Url)).Take(30).ToArray();
    }

    private void DetectBreaking(List<NewsItem> items, bool widgetOnly = false)
    {
        var barDemand = !widgetOnly && BarsOn && Config.BreakingEnabled &&
            (Config.MainSlots().Has(SlotKind.News) || breakingActive);
        if (!barDemand && !BreakingWidgetDemand) return;
        var engine = new BreakingEngine(new BreakingOptions(BreakingEngine.ParseSensitivity(Config.BreakingSensitivity), Config.BreakingKeywords,
            TimeSpan.FromMinutes(Config.BreakingMaxAgeMinutes), breakingFeedback));
        // Several signals, not one word: confirmation by other publishers, speed, freshness, source reliability, disaster data, negative filters (see BreakingEngine).
        // All headlines take part (the read ones too), so that a story keeps its confirmations; only unread ones are announced.
        var candidates = items.Where(i => !NewsKeywordFilter.IsMuted(i, Config.MutedNewsKeywords)).ToList();
        var assessments = engine.Assess(candidates, hazardEvents, DateTimeOffset.Now)
            .OrderByDescending(a => a.Score).ToList();
        breakingEvidence = assessments
            .Where(a => !string.IsNullOrWhiteSpace(a.Item.Url))
            .DistinctBy(a=>StoryGrouping.ReportId(a.Item),StringComparer.Ordinal)
            .Take(30).ToArray();
        var urgent = assessments.Where(a => a.IsBreaking)
            .Where(a => !readStore.IsRead(a.Item.Url))
            .Select(a => a.Item with { Breaking = true, Why = BreakingWhy.Detailed(a, BreakingEngine.ParseSensitivity(Config.BreakingSensitivity)) }).ToList();
        if (BreakingWidgetDemand)
        {
            breakingWidgetItems = urgent.Take(30).ToArray();
            NewsWidgetUpdated?.Invoke();
        }
        // Widget-only use must not show a bar, play an alert, or mark the
        // headline as already announced for a later explicitly enabled bar.
        if (!barDemand || urgent.Count == 0) return;

        breakingVideoContext = urgent[0].Title;
        foreach (var item in urgent.Take(6))
            PublishSuiteEvent(new SuiteEvent(SuiteEventKind.Breaking, "crawler", item.Url,
                item.Title, item.PublishedAt, item.Url, item.Why));
        var isNew = urgent.Where(i => !readStore.IsRead("breaking:" + i.Url)).ToList();
        readStore.MarkReadMany(isNew.Select(i => "breaking:" + i.Url)); // one immediate durable commit for this batch
        // A forecast notice has a shared map link, but is not an RSS article.
        // Repeated RSS refreshes must not drop it or perpetually extend the alert.
        if (breakingActive || isNew.Count > 0)
            breakingItems = urgent.Concat(breakingItems.Where(i => string.IsNullOrEmpty(i.Url) || IsWeatherNotice(i))).ToList();
        if (isNew.Count > 0)
            breakingUntil = DateTimeOffset.Now.AddMinutes(Config.BreakingDurationMinutes);
        if (!breakingActive && isNew.Count > 0) StartBreaking();
        else if (breakingActive)
        {
            if (isNew.Count > 0) PlayAlertSound();
            Window.SetLiveAvailable(HasLive);
        }
    }

    /// <summary>Shows an alert on the bar (like an urgent headline) for every price limit that was just passed.</summary>
    private void CheckPriceAlerts()
    {
        if (disposed || !BarsOn) return;
        var hits = PriceAlertCheck.Evaluate(Config.PriceAlerts, quotes.LastQuotes);
        if (hits.Count == 0)
        {
            PriceAlertCheckpoint.Save(configPath + ".price-alerts.json", Config.PriceAlerts);
            return;
        }
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        foreach (var (alert, quote) in hits)
        {
            var label = string.IsNullOrWhiteSpace(alert.Label) ? quote.Symbol : alert.Label;
            var text = alert.Metric == "changePercent"
                ? $"{label}: {(quote.ChangePercent ?? 0m):+0.##;-0.##;0}% ({(alert.Above ? "≥" : "≤")}{alert.Threshold:0.##}%)"
                : Loc.T(alert.Above ? "alert.above" : "alert.below", label, alert.Threshold.ToString("0.00##", culture), quote.Price.ToString("0.00##", culture));
            if (alert.Metric == "changePercent" && quote.ChangeFromOpen)
                text += Loc.IsGreek ? " · από άνοιγμα" : " · from open";
            text += $" · {quote.AsOf.ToLocalTime():dd/MM HH:mm}" + (quote.Delayed ? (Loc.IsGreek ? " · καθυστέρηση" : " · delayed") : "");
            breakingItems.Add(new NewsItem(text, "", Loc.T("pk.price.alert"), DateTimeOffset.Now,
                Summary: label, Kind: NewsItemKind.News, Trend: alert.Above ? 1 : -1, Breaking: true));
        }
        breakingUntil = DateTimeOffset.Now.AddMinutes(Config.BreakingDurationMinutes);
        if (!breakingActive) StartBreaking();
        PushAll();
        PriceAlertCheckpoint.Save(configPath + ".price-alerts.json", Config.PriceAlerts);
    }

    // ---- weather and map of a city (click on the weather line) ---------------------------------

    private WeatherMapForm? weatherMap;

    private void ShowWeatherMap(NewsItem item, Rectangle barBounds)
    {
        if (disposed || !Config.WeatherMapOnClick || GreekCities.Find(item.Key) is not { } city) return;
        var reading = weatherReadings.FirstOrDefault(r => string.Equals(r.CityId, city.Id, StringComparison.OrdinalIgnoreCase));
        weatherMap?.Close();
        var now = DateTimeOffset.UtcNow;
        if (reading is not null && !HostWeatherFreshness.IsFresh(reading, now, TimeSpan.FromHours(2))) reading = null;
        weatherMap = new WeatherMapForm(city, reading, reading is null || retainedWeatherCities.Contains(city.Id) ||
            !HostWeatherFreshness.IsCurrent(reading, now), barBounds);
        var shown = weatherMap;
        shown.FormClosed += (_, _) => { if (ReferenceEquals(weatherMap, shown)) weatherMap = null; };
        shown.Show();
    }

    // ---- detail card of a disaster (click on the disaster line) ---------------------------------

    private HazardDetailForm? hazardDetail;

    private void ShowHazardDetail(NewsItem item, Rectangle barBounds)
    {
        if (disposed || hazardEvents.FirstOrDefault(e => e.Id == item.Key) is not { } hazard) return;
        hazardDetail?.Close();
        hazardDetail = new HazardDetailForm(hazard, barBounds);
        var shown = hazardDetail;
        shown.FormClosed += (_, _) => { if (ReferenceEquals(hazardDetail, shown)) hazardDetail = null; };
        shown.Show();
    }

    private void StartBreaking()
    {
        breakingActive = true;
        PlayAlertSound();
        Window.StartBreaking();
        Window.SetLiveAvailable(HasLive);
    }

    /// <summary>The short sound of an urgent alert, when the user wants it.</summary>
    private void PlayAlertSound()
    {
        if (!Config.BreakingSound) return;
        AlertSound.Play();
    }

    // ---- severe weather for the user's area ---------------------------------------------------

    private void ToggleLivePreview()
    {
        if (livePreview is { IsDisposed: false })
        {
            CloseLivePreview();
            return;
        }
        // The Live Video Hub is user-initiated, starts muted, and uses only configured channels.
        var choices = LiveVideoPolicy.Select(Config.LiveFeeds, breakingVideoContext);
        if (choices.Count == 0) return;
        livePreview = new LivePreviewForm(choices, Window.Bounds);
        livePreview.FormClosed += (_, _) => livePreview = null;
        livePreview.Show();
    }

    private void CloseLivePreview()
    {
        if (livePreview is { IsDisposed: false }) livePreview.Close();
        livePreview = null;
    }

    private bool quotesFailed;
    private readonly DeferredDemand quoteRetry = new();

    // ---- natural disasters --------------------------------------------------------------------------

    private void ScheduleQuoteRetry()
    {
        if (disposed || !started || !NeedsStocks || !activeServices.TryGetValue("quotes", out var lease)) return;
        var token = lease.Token;
        _ = quoteRetry.RunAsync(token, TimeSpan.FromSeconds(60), () =>
        {
            if (!disposed && started && NeedsStocks && !token.IsCancellationRequested)
                RequestRefresh("quotes", () => RefreshQuotesAsync());
        });
    }

    // ---- portfolio window ---------------------------------------------------------------------------

    public QuoteService QuoteService => quotes;
    public EcbRates Ecb { get; } = new();
    private PortfolioForm? portfolio;
    private bool portfolioOpen;

    /// <summary>Raised on the UI thread after a run of the price sources (the portfolio window shows the new prices).</summary>
    public event Action? QuotesUpdated;

    public void SetPortfolioOpen(bool open)
    {
        portfolioOpen = open;
        if (!open) portfolio = null;
        ReconcileDemand();
        if (open) RequestRefresh("quotes", () => RefreshQuotesAsync(force: true), latest: true);
    }

    /// <summary>Asks the price sources again now (also when no bar shows prices).</summary>
    public void RefreshPortfolio() => RequestRefresh("quotes", () => RefreshQuotesAsync(force: true), latest: true);

    /// <summary>Opens the portfolio window (one at a time) and brings it to the front.</summary>
    public void ShowPortfolio()
    {
        if (disposed) return;
        if (portfolio is { IsDisposed: false })
        {
            portfolio.Activate();
            return;
        }
        portfolio = new PortfolioForm(this);
        portfolio.Show();
    }

    private AnalysisForm? analysis;

    /// <summary>Opens the market-analysis window (candles, back-test, fear &amp; greed, assistant); one at a time.</summary>
    public void ShowAnalysis(int page = 0)
    {
        if (disposed) return;
        if (analysis is { IsDisposed: false })
        {
            analysis.ShowPage(page);
            analysis.Activate();
            return;
        }
        analysis = new AnalysisForm(this);
        analysis.ShowPage(page);
        analysis.FormClosed += (_, _) => { analysis = null; ReconcileDemand(); };
        analysis.Show();
        ReconcileDemand();
    }

    /// <summary>Test aid (--snapshot-analysis): opens the analysis window out of sight, shows one page, saves it as a PNG.</summary>
    public void SnapshotAnalysis(string pngPath, int page, int waitSeconds)
    {
        var form = new AnalysisForm(this) { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 0) };
        form.Show();
        form.ShowPage(page);
        var until = DateTime.UtcNow.AddSeconds(waitSeconds);
        while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(50); }
        using var bmp = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
        bmp.Save(pngPath);
        form.Close();
        form.Dispose();
    }

    /// <summary>Test aid (--snapshot-portfolio): opens the portfolio window out of sight, waits for the prices, saves it as a PNG.</summary>
    public void SnapshotPortfolio(string pngPath, int waitSeconds)
    {
        var form = new PortfolioForm(this) { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 0) };
        form.Show();
        var until = DateTime.UtcNow.AddSeconds(waitSeconds);
        while (DateTime.UtcNow < until)
        {
            Application.DoEvents();
            Thread.Sleep(50);
        }
        using var bmp = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
        bmp.Save(pngPath);
        form.Close();
    }

    private void OnPluginFeedsChanged()
    {
        if (disposed || Window is null || !Window.IsHandleCreated) return;   // a plugin can register a feed while the host is still being built
        try { Window.BeginInvoke(new Action(() => { if (!disposed) PushAll(); })); }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        CloseStandaloneWidgets();
        StopActivityTimeline();
        CancelResumeRefresh();
        CancelHistoryBackfill();
        sessionCts?.Cancel();
        sessionCts?.Dispose();
        sessionCts = null;
        suiteDispatcher?.Dispose();
        suiteDispatcher = null;
        Loc.Changed -= OnLanguageChanged;
        OpsisNewsCrawler.Plugin.Abstractions.PluginFeeds.Changed -= OnPluginFeedsChanged;
        if (pluginFeedCacheInvalidator is not null)
            OpsisNewsCrawler.Plugin.Abstractions.PluginFeeds.Changed -= pluginFeedCacheInvalidator;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        cts.Cancel();
        foreach (var source in activeServices.Values) { source.Cancel(); source.Dispose(); }
        activeServices.Clear();
        refreshScheduler.Dispose();
        refreshTimer.Dispose();
        performanceTimer.Dispose();
        updateLease?.Cancel();
        updateLease?.Dispose();
        updateLease = null;
        updateTimer.Dispose();
        quoteTimer.Dispose();
        snoozeTimer.Dispose();
        hotkey?.Dispose();
        weatherTimer.Dispose();
        hazardTimer.Dispose();
        alertTimer.Dispose();
        miniWeather?.Dispose();
        breakingTimer.Dispose();
        CloseLivePreview();
        weatherMap?.Close();
        weatherMap = null;
        hazardDetail?.Close();
        hazardDetail = null;
        portfolio?.Close();
        portfolio = null;
        analytics?.Close();
        analytics = null;
        analysis?.Close();
        analysis = null;
        welcome?.Dispose();
        welcome = null;
        suite?.Dispose();
        suite = null;
        newsArchive?.Flush(DateTimeOffset.UtcNow);
        quoteService?.Store.Save();
        news.Dispose();
        SecondWindow?.Dispose();
        foreach (var extra in ExtraWindows) extra.Dispose();
        monitorWindows.Clear();
        Window.Dispose();
        cts.Dispose();
    }
}
