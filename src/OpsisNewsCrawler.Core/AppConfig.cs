using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpsisNewsCrawler.Core;

public sealed class FeedSource
{
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public bool Enabled { get; set; } = true;

    public FeedSource() { }
    public FeedSource(string name, string url) { Name = name; Url = url; }
}

/// <summary>A named set of feeds. The four built-in ones match <see cref="TickerMode"/>; users can add their own.</summary>
public sealed class FeedCategory
{
    public string Id { get; set; } = "";
    public string NameEl { get; set; } = "";
    public string NameEn { get; set; } = "";
    public bool BuiltIn { get; set; }
    public List<FeedSource> Feeds { get; set; } = new();

    /// <summary>The name in the language of the UI (Greek or English only: no mixed "Ελληνικά / English" labels).</summary>
    [JsonIgnore]
    public string DisplayName => Loc.Pick(NameEl, NameEn);
}

/// <summary>
/// User settings, stored as JSON in %AppData%\OpsisNewsCrawler\config.json.
/// </summary>
public sealed class AppConfig
{
    public const int MaxConfigBytes = 32 * 1024 * 1024;
    private string? blockedRecoveryPath;
    public const int MinRefreshSeconds = 30;
    public const int MaxRefreshSeconds = 3600;
    public const int MinScrollSpeed = 10;
    public const int MaxScrollSpeed = 400;

    public string Language { get; set; } = "el";
    public TickerMode Mode { get; set; } = TickerMode.Economy;
    public TickerPosition Position { get; set; } = TickerPosition.TaskbarIntegrated;   // default: in the free part of the taskbar, between the weather and the date
    public int NewsRefreshSeconds { get; set; } = 300;
    public bool PauseOnOtherWindow { get; set; } = true;
    public bool FollowTaskbar { get; set; } = true;
    public int MaxItemsPerFeed { get; set; } = 8;
    public int ScrollSpeed { get; set; } = 60; // pixels per second

    // Speeds of the other bars and of the second half of a split bar; 0 = the same as ScrollSpeed. Valid values: 0 or MinScrollSpeed..MaxScrollSpeed.
    public int MainSpeedB { get; set; }
    public int SecondSpeed { get; set; }
    public int SecondSpeedB { get; set; }
    public int MiniSpeed { get; set; }
    public int MiniSpeedB { get; set; }
    public int MonitorSpeed { get; set; }
    public int MonitorSpeedB { get; set; }

    /// <summary>0 stays 0 ("like the main bar"), anything else is kept between the minimum and the maximum speed.</summary>
    /// <summary>
    /// Copies every plain setting (numbers, switches, text, enums) from <paramref name="from"/> to <paramref name="to"/>; lists and objects are left alone.
    /// The settings window uses it to find the default value of the controls of one card without touching the lists the user is editing.
    /// </summary>
    public static void CopyScalars(AppConfig from, AppConfig to)
    {
        foreach (var p in typeof(AppConfig).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length != 0) continue;
            if (!(p.PropertyType.IsValueType || p.PropertyType == typeof(string))) continue;
            p.SetValue(to, p.GetValue(from));
        }
    }

    public static int CleanSpeed(int value) => value <= 0 ? 0 : Math.Clamp(value, MinScrollSpeed, MaxScrollSpeed);
    public bool PauseOnHover { get; set; } = true;
    public bool ShowPreview { get; set; } = true;
    public bool ShowIcons { get; set; } = true;
    public bool HideRead { get; set; } = true;

    /// <summary>P1 Opsis Widget Studio. Keys are the existing five host widget kinds.
    /// No new plugin contract, background process, or wallpaper/DeskStrip surface.</summary>
    public Dictionary<string, WidgetStudioProfile> WidgetProfiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Local standalone window bounds only. The Spectrum host retains its own widget placement.</summary>
    public Dictionary<string, WidgetWindowPlacement> StandaloneWidgetPlacements { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Discard dated RSS items older than this many hours. Undated items are retained.</summary>
    public int NewsMaxAgeHours { get; set; } = 168;

    /// <summary>When true, show the newest stories first instead of rotating fairly between feeds.</summary>
    public bool NewsSortNewestFirst { get; set; }

    /// <summary>Only display headlines/summaries that mention an enabled Athens/Euronext watchlist instrument.</summary>
    public bool StockNewsOnly { get; set; }

    /// <summary>Words or phrases excluded from the ticker news and breaking-news detection.</summary>
    public List<string> MutedNewsKeywords { get; set; } = new();

    /// <summary>Master switch: false hides every bar and stops all downloads until it is turned on again.</summary>
    public bool BarsEnabled { get; set; } = true;
    /// <summary>Ctrl+Alt+N shows / hides all bars from anywhere (standalone app only).</summary>
    public bool ToggleHotkey { get; set; }

    /// <summary>The icon in the notification area shows a little bar with the four kinds of news passing by (newspaper, ball, shield, chart and coins).</summary>
    public bool TrayIconAnimated { get; set; } = true;

    /// <summary>The user's own API key for the optional assistant in the markets window, encrypted for this Windows account (empty = assistant off). Never exported.</summary>
    public string AiKeyProtected { get; set; } = "";

    /// <summary>OFF by default: fill the price history from Yahoo Finance (unofficial; its terms do not allow automated use - the user's own choice and risk).</summary>
    public bool HistoryFromYahoo { get; set; }
    public string AiModel { get; set; } = AiAssistant.DefaultModel;
    public string KombosTokenProtected { get; set; } = "";
    public int KombosGatewayPort { get; set; } = 8420;
    /// <summary>When true the assistant also gets the delayed prices and the portfolio of the user with every question; when false only the question.</summary>
    public bool AiShareData { get; set; }

    /// <summary>The holdings shown in the portfolio window (quantity and average price; profit and loss are computed).</summary>
    public List<PortfolioPosition> Portfolio { get; set; } = new();
    /// <summary>Optional local transaction ledger; holdings remain authoritative until explicitly reconciled.</summary>
    public List<PortfolioTransaction> PortfolioTransactions { get; set; } = new();
    /// <summary>User-imported unadjusted prices and complete stated corporate-action coverage.
    /// Separate basis from ordinary sampled/possibly adjusted quote history.</summary>
    public List<MarketCorporateHistory> CorporateReturnHistories { get; set; } = new();
    /// <summary>Imported economic releases; offline copies with explicit source attribution.</summary>
    public List<EconomicEvent> EconomicEvents { get; set; } = new();
    /// <summary>Explicit cancellation revision watermarks, saved atomically with the existing calendar.</summary>
    public List<EconomicCancellation> EconomicCancellations { get; set; } = new();
    /// <summary>Saved local topic watchlists. No remote profiling.</summary>
    public List<TopicWatch> TopicWatches { get; set; } = new();
    /// <summary>Local editorial grouping: hashed report identity to explicit group ID.</summary>
    public Dictionary<string, string> StoryGroupAssignments { get; set; } = new();
    /// <summary>N39: keep a local archive of headlines for offline search (off unless the user turns it on).</summary>
    public bool ArchiveNews { get; set; }
    /// <summary>Opt-in local bounded suite event history; independent of headline archive.</summary>
    public bool ArchiveSuiteActivity { get; set; }

    /// <summary>Cities (ids of <see cref="GreekCities"/>) shown by a bar whose content is "Weather", in this order.</summary>
    public List<string> WeatherCities { get; set; } = GreekCities.DefaultSelection.ToList();

    /// <summary>Places added by search, postcode or coordinates (any town, village or island): shown in the weather list next to the built-in cities.</summary>
    public List<GreekCity> CustomPlaces { get; set; } = new();

    // ---- natural disasters (USGS, EMSC, GDACS, NASA EONET) ----
    /// <summary>Which organisations are asked: 1 USGS, 2 EMSC, 4 GDACS, 8 NASA EONET (15 = all).</summary>
    public int HazardSources { get; set; } = 15;
    /// <summary>"greece" (Greece, its seas and neighbours), "europe" or "world".</summary>
    public string HazardRegion { get; set; } = "greece";
    /// <summary>Earthquakes weaker than this are not shown.</summary>
    public double HazardMinMagnitude { get; set; } = 4.0;
    /// <summary>Events older than this are not shown.</summary>
    public int HazardMaxAgeHours { get; set; } = 48;
    /// <summary>Kinds shown (names of <see cref="HazardKind"/>); empty = all.</summary>
    public List<string> HazardKinds { get; set; } = new();
    public int HazardRefreshMinutes { get; set; } = 15;
    /// <summary>The warning symbol of the animated icon shows the highest active level, also when no bar shows disasters.</summary>
    public bool HazardInIcon { get; set; } = true;
    /// <summary>The weather symbol of the animated icon shows the current weather of the first city (fetched even when no bar shows weather).</summary>
    public bool WeatherInIcon { get; set; } = true;

    /// <summary>The small weather bar on the desktop (one city: icon, temperature, wind, humidity). Click it for the next selected city.</summary>
    public bool MiniWeatherEnabled { get; set; }
    /// <summary>Position of the small weather bar; int.MinValue = in the middle of the desktop.</summary>
    public int MiniWeatherX { get; set; } = int.MinValue;
    public int MiniWeatherY { get; set; } = int.MinValue;
    public int MiniWeatherWidth { get; set; } = 620;
    public int MiniWeatherHeight { get; set; } = 56;
    /// <summary>False (default): the bar lies on the desktop and every other window covers it. True: it stays above other windows.</summary>
    public bool MiniWeatherOnTop { get; set; }
    /// <summary>Shape of the desktop bar: "rect" (default), "rounded" or "pill" (a capsule with fully round ends).</summary>
    public string DesktopBarShape { get; set; } = "rect";
    /// <summary>Shape of the main bar, the second bar and the bars of the other monitors: "rect" (default), "rounded" or "pill".</summary>
    public string BarShape { get; set; } = "rect";
    /// <summary>True (default): while an auto-hiding taskbar is hidden (and a bar inside it with it) the desktop bar appears, at the place and size the user chose, even if it is switched off otherwise.</summary>
    public bool MiniWhenTaskbarHidden { get; set; } = true;

    /// <summary>What the desktop bar (the small free-floating one) shows; empty = weather (the old behaviour). Same spec strings as <see cref="MainSlotA"/>.</summary>
    public string MiniSlotA { get; set; } = "";
    public string MiniSlotB { get; set; } = "";

    /// <summary>Weather details shown after the temperature: "wind", "humidity", "feels", "rain", "cloud", "pressure", "gusts".</summary>
    public List<string> WeatherFields { get; set; } = new() { "wind", "humidity" };

    /// <summary>Ask GitHub once a day whether a newer release exists. Off until the user turns it on; nothing is installed without asking.</summary>
    /// <summary>Look for a new version at every start and every 12 hours (GearWin's logic). On by default; nothing is installed without a click.</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>Standalone update presentation. Existing profiles keep Windows notifications until explicitly changed.</summary>
    public bool UseCustomUpdateNotification { get; set; }
    /// <summary>The release tag the user was already told about (a notification is shown once per version).</summary>
    public string LastNotifiedUpdate { get; set; } = "";

    /// <summary>"auto" (follow the detected hardware), "low", "balanced" or "high" (force a tier). Inside Opsis, "auto" follows the tier Opsis reports.</summary>
    public string PerformanceMode { get; set; } = "auto";

    /// <summary>"normal" = regular data plan; "metered" = prefer lower network usage.
    /// Explicit choice because legacy desktop Win32 APIs cannot reliably tell which plans are billed.</summary>
    public string NetworkCostMode { get; set; } = "normal";
    public string UiComplexityMode { get; set; } = "expert";

    /// <summary>When the user was last asked about an older per-user copy that is still installed next to this machine-wide one (asked again after a week).</summary>
    public DateTimeOffset? DuplicateInstallAskedAt { get; set; }

    /// <summary>Set (not saved) when the setup wrote <c>"StartWithWindows": true</c> into first-run.json: the program then writes its own per-user Run value.</summary>
    [JsonIgnore] public bool StartWithWindowsRequested { get; set; }
    /// <summary>Version (major.minor) for which the welcome guide was shown; "" = never.</summary>
    public string WelcomeSeenVersion { get; set; } = "";
    /// <summary>"Don't show again" in the welcome guide.</summary>
    public bool WelcomeDisabled { get; set; }
    /// <summary>Version for which the Opsis family window was offered after the welcome guide.</summary>
    public string SuiteOfferedVersion { get; set; } = "";
    /// <summary>1 = current update logic. Preserve an explicit user choice when migrating older settings.</summary>
    public int UpdateLogicVersion { get; set; }
    public DateTimeOffset LastUpdateCheck { get; set; } = DateTimeOffset.MinValue;

    /// <summary>Fade the text out at both ends of the bar.</summary>
    public bool EdgeFade { get; set; }

    /// <summary>"system", "light" or "dark".</summary>
    public string ThemeMode { get; set; } = "system";   // system | light | dark | Midnight | Forest | Dawn | Contrast | host (follow Opsis, only inside Opsis)
    public bool ThemeIndependentMigrated { get; set; }  // inside Opsis the crawler used to follow the Opsis colours only: existing installs keep that once, as the explicit "host" choice
    /// <summary>Take the accent colour from Windows (as in Opsis). Used by the light/dark/named themes when the program runs on its own.</summary>
    public bool ThemeFollowAccent { get; set; }
    public int OpacityPercent { get; set; } = 94;

    /// <summary>Opacity of the settings window itself (the standalone one), like Opsis' window opacity: 60-100.</summary>
    public int SettingsOpacityPercent { get; set; } = 100;

    // Custom position (screen coordinates; CustomWidth 0 = not set yet).
    public int CustomMonitor { get; set; }

    /// <summary>Extra bars on the other monitors (one per screen, each with its own content). The main bar stays on the primary screen.</summary>
    public List<MonitorBar> MonitorBars { get; set; } = new();
    public int CustomX { get; set; }
    public int CustomY { get; set; }
    public int CustomWidth { get; set; }

    /// <summary>
    /// Bottom/Top only: make Windows keep maximized windows (and Opsis widgets / DeskZones) out of the strip.
    /// null = automatic: on when hosted by Opsis, off when standalone.
    /// </summary>
    public bool? ReserveScreenSpace { get; set; }

    // Taskbar-integrated mode (experimental): the free span of the taskbar, measured from its edges.
    /// <summary>Measure the free span of the taskbar automatically (UI Automation); the offsets below are the fallback.</summary>
    public bool TaskbarAutoDetect { get; set; } = true;
    public int TaskbarLeftOffset { get; set; } = 420;
    public int TaskbarRightOffset { get; set; } = 330;

    // ---- bar background material ----
    /// <summary>"acrylic" (Windows accent state 4), "blur" (state 3) or "gradient" (state 2, the light-blue look).</summary>
    public string BarBackdrop { get; set; } = "acrylic";
    public string TaskbarBarBackdrop { get; set; } = "blur";

    // ---- bar colour ----
    /// <summary>Colour of the main bar: "theme" (follows the Opsis / crawler / Windows theme), "lightblue", "accent" (the Windows accent colour) or "custom".</summary>
    public string BarColorMode { get; set; } = "theme";

    /// <summary>The user's own colour (0xRRGGBB) used when <see cref="BarColorMode"/> is "custom".</summary>
    public int BarCustomColor { get; set; } = 0x4A90D9;

    /// <summary>Colour of the bar inside the taskbar: "taskbar" (completely clear), "lightblue", "accent" or "custom".</summary>
    public string TaskbarBarColorMode { get; set; } = "taskbar";
    public int TaskbarBarCustomColor { get; set; } = 0x4A90D9;

    // ---- bars ----
    /// <summary>What the main bar shows: news, quotes, or both (the bar is split in the middle).</summary>
    public BarContent MainContent { get; set; } = BarContent.News;

    /// <summary>When the main bar shows both: quotes in the left half (true) or in the right half (false).</summary>
    public bool SplitStocksOnLeft { get; set; }

    /// <summary>A second bar inside the taskbar (the main bar then must not be the taskbar one).</summary>
    public bool SecondBarEnabled { get; set; }
    public BarContent SecondContent { get; set; } = BarContent.Stocks;

    // The same choices as above, but each bar can carry up to two parts and each part can be news of any category,
    // quotes or weather. Empty = not set yet: the old MainContent / SecondContent / SplitStocksOnLeft values apply.
    // Spec strings: "news", "news:<category id>", "stocks", "weather".
    public string MainSlotA { get; set; } = "";
    public string MainSlotB { get; set; } = "";
    public string SecondSlotA { get; set; } = "";
    public string SecondSlotB { get; set; } = "";

    public BarSlots MainSlots() => BarSpec.Resolve(MainSlotA, MainSlotB, MainContent, SplitStocksOnLeft);
    public BarSlots SecondSlots() => BarSpec.Resolve(SecondSlotA, SecondSlotB, SecondContent, false);
    public BarSlots MiniSlots() => BarSpec.Resolve(MiniSlotA, MiniSlotB, BarContent.Weather, false);

    // ---- breaking news ----
    /// <summary>An urgent headline turns the main bar red with capital letters and a short intro animation.</summary>
    public bool BreakingEnabled { get; set; } = true;

    /// <summary>A click on a city of the weather line opens a window with the weather and a map.</summary>
    public bool WeatherMapOnClick { get; set; } = true;

    /// <summary>A short alert sound when an urgent headline, a price alert or a severe-weather warning appears.</summary>
    public bool BreakingSound { get; set; } = true;

    /// <summary>Warnings of severe weather for the user's area (computed from the Open-Meteo forecast; not the official bulletin).</summary>
    public bool WeatherAlertsEnabled { get; set; } = true;

    /// <summary>Id of the city whose weather is watched; empty = the first city of the weather flow (Athens when none).</summary>
    public string AlertCityId { get; set; } = "";

    public GreekCity ResolveAlertCity() =>
        GreekCities.Find(AlertCityId) ?? GreekCities.Find(WeatherCities.FirstOrDefault()) ?? GreekCities.Find("athens") ?? GreekCities.All[0];

    /// <summary>
    /// "Extra words I care about" (compared without accents and case): a small hint for the urgent-news score, never a reason alone. The urgent words of
    /// the program (BREAKING, ΕΚΤΑΚΤΟ ...) are built in, so older files that list them have them removed.
    /// </summary>
    public List<string> BreakingKeywords { get; set; } = new();

    /// <summary>"auto" (the default): on a transparent bar the text turns light or dark so that it can always be read; "fixed": the colour of the theme.</summary>
    public string TextColorMode { get; set; } = "auto";

    /// <summary>A soft shadow behind the text of the bars (a second help for busy backgrounds).</summary>
    public bool TextShadow { get; set; }

    // ---- text and size of each bar (empty family = the default font; 100 % = the normal text size; height 0 = automatic) ----
    public string MainFontFamily { get; set; } = "";
    public int MainFontPercent { get; set; } = 100;
    public int MainBarHeight { get; set; }
    public string SecondFontFamily { get; set; } = "";
    public int SecondFontPercent { get; set; } = 100;
    public string MiniFontFamily { get; set; } = "";
    public int MiniFontPercent { get; set; } = 100;
    public string MonitorFontFamily { get; set; } = "";
    public int MonitorFontPercent { get; set; } = 100;
    public int MonitorBarHeight { get; set; }

    public const int MinFontPercent = 60, MaxFontPercent = 160;
    public static int CleanFontPercent(int value) => Math.Clamp(value, MinFontPercent, MaxFontPercent);
    public static int CleanBarHeight(int value) => value <= 0 ? 0 : Math.Clamp(value, 24, 200);
    public static string CleanFontFamily(string? value) { var name = (value ?? "").Trim(); return name.Length > 64 ? name[..64] : name; }

    /// <summary>The most lines one plugin feed shows in a bar (5-200).</summary>
    public int PluginFeedMaxLines { get; set; } = 50;

    /// <summary>The order of the lines of rich plugin feeds: "priority" (importance), "yearAsc" (oldest first) or "yearDesc" (newest first).</summary>
    public string PluginFeedOrder { get; set; } = "priority";

    /// <summary>Two-letter code of the user's country: rich feed lines for another country are left out (empty = all countries).</summary>
    public string PluginFeedCountry { get; set; } = "";

    /// <summary>Keys of the plugin feeds (history / calendar flows of plugins) that the user switched off; a switched-off feed shows nothing in the bars.</summary>
    public List<string> DisabledPluginFeeds { get; set; } = new();

    /// <summary>How easily news counts as urgent: "strict" | "normal" | "sensitive" (see <see cref="BreakingEngine"/>).</summary>
    public string BreakingSensitivity { get; set; } = "normal";

    /// <summary>Only headlines published in the last N minutes count.</summary>
    public int BreakingMaxAgeMinutes { get; set; } = 180;

    /// <summary>The red state lasts this long, or until the user opens the urgent headline.</summary>
    public int BreakingDurationMinutes { get; set; } = 30;

    /// <summary>Live video sources for the preview window (shown on request while breaking news is active).</summary>
    public List<LiveFeed> LiveFeeds { get; set; } = new();

    // ---- quotes ----
    public List<QuoteInstrument> Watchlist { get; set; } = QuoteInstrument.Defaults();
    public int QuoteRefreshSeconds { get; set; } = 60;
    /// <summary>Price limits that raise an alert on the bar.</summary>
    public List<PriceAlert> PriceAlerts { get; set; } = new();

    /// <summary>Id of the category shown in the strip (a built-in mode name or a user category).</summary>
    public string ActiveCategory { get; set; } = nameof(TickerMode.Economy);
    public List<FeedCategory> Categories { get; set; } = new();

    /// <summary>Legacy: the pre-0.8 per-mode feed lists. Only read to migrate into <see cref="Categories"/>.</summary>
    public Dictionary<string, List<FeedSource>> Feeds { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string DefaultPath => Path.Combine(CrawlerDataPaths.Root, "config.json");

    public static Dictionary<string, List<FeedSource>> DefaultFeeds() => new()
    {
        [nameof(TickerMode.Economy)] = new()
        {
            new("Ναυτεμπορική", "https://www.naftemporiki.gr/feed/"),
            new("OT.gr", "https://www.ot.gr/feed/"),
            new("Bankingnews", "https://www.bankingnews.gr/rss"),
            new("Mononews", "https://www.mononews.gr/feed"),
        },
        [nameof(TickerMode.Market)] = new()
        {
            new("Bankingnews", "https://www.bankingnews.gr/rss"),
            new("Ναυτεμπορική", "https://www.naftemporiki.gr/feed/"),
        },
        [nameof(TickerMode.International)] = new()
        {
            new("in.gr – Κόσμος", "https://www.in.gr/world/feed/"),
            new("BBC World", "https://feeds.bbci.co.uk/news/world/rss.xml"),
        },
        [nameof(TickerMode.Greece)] = new()
        {
            new("ΕΡΤ", "https://www.ertnews.gr/feed/"),
            new("in.gr", "https://www.in.gr/feed/"),
            new("iefimerida", "https://www.iefimerida.gr/rss.xml"),
        },
        // Defence and diplomacy: Greek defence sites, the two big English defence desks and Politico Europe for diplomacy.
        [nameof(TickerMode.Defence)] = new()
        {
            new("Defence Point", "https://www.defence-point.gr/news/feed/"),
            new("Defence Review", "https://www.defencereview.gr/feed/"),
            new("Militaire.gr", "https://www.militaire.gr/feed/"),
            new("Breaking Defense", "https://breakingdefense.com/feed/"),
            new("Defense News", "https://www.defensenews.com/arc/outboundfeeds/rss/?outputType=xml"),
            new("POLITICO Europe", "https://www.politico.eu/feed/"),
        },
        [nameof(TickerMode.Sports)] = new()
        {
            new("Gazzetta", "https://www.gazzetta.gr/rss"),
            new("in.gr – Αθλητικά", "https://www.in.gr/sports/feed/"),
            new("BBC Sport", "https://feeds.bbci.co.uk/sport/rss.xml") { Enabled = false },
            new("ESPN", "https://www.espn.com/espn/rss/news") { Enabled = false },
        },
    };

    private static readonly (TickerMode Mode, string El, string En)[] BuiltInNames =
    {
        (TickerMode.Economy, "Οικονομία", "Economy"),
        (TickerMode.Market, "Αγορές", "Markets"),
        (TickerMode.International, "Διεθνή", "International"),
        (TickerMode.Greece, "Ελλάδα", "Greece"),
        (TickerMode.Defence, "Άμυνα & Διπλωματία", "Defence & Diplomacy"),
        (TickerMode.Sports, "Αθλητικά", "Sports"),
    };

    public const string AthensIssuerFeed = "https://athens.euronext.com/en/rss/issuer-announcements";
    public const string AthensCorporateActionsFeed = "https://athens.euronext.com/en/rss/corporate-actions";
    public const string AthensFinancialDataFeed = "https://athens.euronext.com/en/rss/financial-data";

    /// <summary>Suggested sites the user can add to any category with one click. No new automatic feed subscription.</summary>
    public static IReadOnlyList<FeedSource> PresetFeeds { get; } = new List<FeedSource>
    {
        new("in.gr – Κόσμος", "https://www.in.gr/world/feed/"),
        new("BBC World", "https://feeds.bbci.co.uk/news/world/rss.xml"),
        new("The Guardian – World", "https://www.theguardian.com/world/rss"),
        new("Al Jazeera", "https://www.aljazeera.com/xml/rss/all.xml"),
        new("Deutsche Welle", "https://rss.dw.com/rdf/rss-en-all"),
        new("ΕΡΤ News", "https://www.ertnews.gr/feed/"),
        new("Καθημερινή", "https://www.kathimerini.gr/feed/"),
        new("Ναυτεμπορική", "https://www.naftemporiki.gr/feed/"),
        new("CNBC – Top News", "https://www.cnbc.com/id/100003114/device/rss/rss.html"),
        new("Euronext Athens · Issuer announcements", AthensIssuerFeed),
        new("Euronext Athens · Corporate actions", AthensCorporateActionsFeed),
        new("Euronext Athens · Financial data", AthensFinancialDataFeed),
        new("Euronews", "https://www.euronews.com/rss?format=mrss&level=theme&name=news"),
        new("Defence Point", "https://www.defence-point.gr/news/feed/"),
        new("Breaking Defense", "https://breakingdefense.com/feed/"),
        new("Gazzetta", "https://www.gazzetta.gr/rss"),
        new("BBC Sport", "https://feeds.bbci.co.uk/sport/rss.xml"),
    };

    public IReadOnlyList<FeedSource> GetFeeds(TickerMode mode) => GetFeeds(mode.ToString());

    /// <summary>Enabled feeds of a category (by id). Unknown id → first category.</summary>
    public IReadOnlyList<FeedSource> GetFeeds(string categoryId)
    {
        var cat = FindCategory(categoryId) ?? Categories.FirstOrDefault();
        return cat is null ? new List<FeedSource>() : cat.Feeds.Where(f => f.Enabled).ToList();
    }

    public FeedCategory? FindCategory(string? id) =>
        Categories?.FirstOrDefault(c => c is not null && string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));

    public int RefreshIntervalSeconds => Math.Clamp(NewsRefreshSeconds, MinRefreshSeconds, MaxRefreshSeconds);

    /// <summary>True when this run created the settings file (nothing was saved before): the app opens the settings once.</summary>
    [JsonIgnore]
    public bool IsFirstRun { get; private set; }

    public static AppConfig Load(string? path = null)
    {
        path ??= DefaultPath;
        AppConfig config;
        try
        {
            // Settings from the first versions (folder "DeskTicker") are copied once.
            if (!CrawlerDataPaths.IsRedirected && path == DefaultPath && !File.Exists(path))
            {
                var legacy = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskTicker", "config.json");
                if (File.Exists(legacy))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.Copy(legacy, path);
                }
            }

            if (!File.Exists(path))
            {
                config = new AppConfig { IsFirstRun = true };
                config.Normalize();
                // Apply the one-time setup choices before creating the first config.
                ApplyFirstRun(config, path);
                config.Save(path);
                return config;
            }

            // Decode once: migration must inspect the same bounded document as the typed settings.
            var document = BoundedLocalFile.ReadJson<JsonElement>(path, MaxConfigBytes, JsonOptions);
            config = document.Deserialize<AppConfig>(JsonOptions) ?? throw new JsonException("settings cannot be null");
            config.AdoptLegacyGateway(document);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // An unreadable file is kept as config.json.bad instead of being overwritten by the defaults.
            var recovered = ex is (JsonException or NotSupportedException) && SafeFile.TryKeepAsBad(path);
            config = new AppConfig { blockedRecoveryPath = recovered ? null : path };
        }

        config.Normalize();
        ApplyFirstRun(config, path);
        return config;
    }

    /// <summary>
    /// The installer writes `first-run.json` ({"Position":"BottomTaskbar"|"TaskbarIntegrated"}) next to the config with the
    /// bar the user chose as the default. It is applied once and deleted.
    /// </summary>
    private static void ApplyFirstRun(AppConfig config, string configPath)
    {
        var file = Path.Combine(Path.GetDirectoryName(configPath) ?? "", "first-run.json");
        try
        {
            if (!File.Exists(file)) return;
            var marker = BoundedLocalFile.Read(file, 64 * 1024);
            if (marker is null) return;
            using var doc = JsonDocument.Parse(marker);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
            // An existing config is authoritative, even if an old setup marker survived.
            if (config.IsFirstRun && doc.RootElement.TryGetProperty("Language", out var lang) &&
                lang.ValueKind == JsonValueKind.String && lang.GetString() is { Length: > 0 } code)
                config.Language = code;
            if (doc.RootElement.TryGetProperty("StartWithWindows", out var sw) && sw.ValueKind == JsonValueKind.True) config.StartWithWindowsRequested = true;
            if (config.IsFirstRun && doc.RootElement.TryGetProperty("Position", out var p) &&
                p.ValueKind == JsonValueKind.String && Enum.TryParse<TickerPosition>(p.GetString(), true, out var position) &&
                position is TickerPosition.BottomTaskbar or TickerPosition.TaskbarIntegrated)
            {
                config.Position = position;
                if (position == TickerPosition.TaskbarIntegrated) config.SecondBarEnabled = false;
            }
            if (config.IsFirstRun && !config.TrySave(configPath)) return;
            // Keep a requested startup action until the real standalone app
            // confirms that it has written the correct per-user Run entry.
            // Config readers (including the hosted plugin) cannot consume it.
            if (!config.StartWithWindowsRequested) File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }
    }

    public void AcknowledgeStartupRegistration(string configPath)
    {
        if (!StartWithWindowsRequested) return;
        try
        {
            File.Delete(Path.Combine(Path.GetDirectoryName(configPath) ?? "", "first-run.json"));
            StartWithWindowsRequested = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("Startup handoff acknowledgement failed: " + ex.GetType().Name);
        }
    }

    // Older parallel builds stored an explicit gateway switch and separate encrypted
    // token. Migrate local settings only, never portable imports. An enabled legacy
    // gateway must not silently become a direct/paid API route after upgrading.
    private void AdoptLegacyGateway(JsonElement document)
    {
        if (!document.TryGetProperty("AiGatewayEnabled", out var enabled) ||
            enabled.ValueKind == JsonValueKind.False) return;
        // A malformed legacy switch also fails closed rather than selecting direct AI.
        if (!KombosAssistant.IsRoute(AiModel)) AiModel = KombosAssistant.Auto;
        if (!document.TryGetProperty(nameof(KombosTokenProtected), out _) &&
            document.TryGetProperty("AiGatewayTokenProtected", out var token) &&
            token.ValueKind == JsonValueKind.String)
            KombosTokenProtected = token.GetString() ?? "";
        if (!document.TryGetProperty(nameof(KombosGatewayPort), out _) &&
            document.TryGetProperty("AiGatewayPort", out var port))
            KombosGatewayPort = port.ValueKind == JsonValueKind.Number &&
                port.TryGetInt32(out int value) ? value : 0;
        // Consent is route-specific: ask again before sharing financial data.
        AiShareData = false;
    }

    /// <summary>Strict import: invalid typed JSON is never converted into default settings.
    /// The chosen source is not modified and the installer handoff is not consumed.</summary>
    public static AppConfig ReadForImport(string path)
    {
        var config = BoundedLocalFile.ReadJson<AppConfig>(path, MaxConfigBytes, JsonOptions)
            ?? throw new JsonException("settings cannot be null");
        config.Normalize();
        return config;
    }

    /// <summary>Portable settings exclude credentials and any permission to share portfolio data.
    /// The local configuration is never mutated to produce an export.</summary>
    public void WritePortableSettings(string path)
    {
        var node = JsonSerializer.SerializeToNode(this, JsonOptions)!.AsObject();
        node.Remove(nameof(StandaloneWidgetPlacements)); // machine-local monitor geometry, not portable preferences
        node.Remove(nameof(AiKeyProtected));
        node.Remove(nameof(KombosTokenProtected));
        node.Remove(nameof(AiModel));
        node.Remove(nameof(KombosGatewayPort));
        node[nameof(AiShareData)] = false;
        SafeFile.WriteAllText(path, node.ToJsonString(JsonOptions));
    }

    /// <summary>Do not allow a portable import to replace locally authorized AI destinations or credentials.</summary>
    public static bool IsLocalAiSetting(string name) => name is
        nameof(AiKeyProtected) or nameof(KombosTokenProtected) or nameof(AiModel) or nameof(KombosGatewayPort)
        or "AiGatewayEnabled" or "AiGatewayPort" or "AiGatewayTokenProtected";

    public void Save(string? path = null) => TrySave(path);

    /// <summary>Saves like <see cref="Save"/> (a failure never crashes the ticker) but tells the caller whether the file was really written, so a multi-step change can roll back.</summary>
    public bool TrySave(string? path = null)
    {
        path ??= DefaultPath;
        if (string.Equals(blockedRecoveryPath, path, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            SafeFile.WriteAllTextIfChanged(path, JsonSerializer.Serialize(this, JsonOptions));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal void Normalize()
    {
        if (UpdateLogicVersion < 1) UpdateLogicVersion = 1;
        NewsRefreshSeconds = RefreshIntervalSeconds;
        PerformanceMode = PerformanceClassifier.ModeText(PerformanceClassifier.ParseMode(PerformanceMode));
        UiComplexityMode = UiComplexity.ToText(UiComplexity.Parse(UiComplexityMode));
        NetworkCostMode = NetworkCostMode == "metered" ? "metered" : "normal";   // "auto" | "low" | "balanced" | "high"
        MaxItemsPerFeed = Math.Clamp(MaxItemsPerFeed, 1, 50);
        NewsMaxAgeHours = Math.Clamp(NewsMaxAgeHours, 1, 720);
        MutedNewsKeywords = (MutedNewsKeywords ?? new()).Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToList();
        ScrollSpeed = Math.Clamp(ScrollSpeed, MinScrollSpeed, MaxScrollSpeed);
        MainSpeedB = CleanSpeed(MainSpeedB); SecondSpeed = CleanSpeed(SecondSpeed); SecondSpeedB = CleanSpeed(SecondSpeedB);
        MiniSpeed = CleanSpeed(MiniSpeed); MiniSpeedB = CleanSpeed(MiniSpeedB); MonitorSpeed = CleanSpeed(MonitorSpeed); MonitorSpeedB = CleanSpeed(MonitorSpeedB);
        if (!Enum.IsDefined(Mode)) Mode = TickerMode.Economy;
        if (!Enum.IsDefined(Position)) Position = TickerPosition.BottomTaskbar;
        OpacityPercent = Math.Clamp(OpacityPercent, 30, 100);
        SettingsOpacityPercent = Math.Clamp(SettingsOpacityPercent, 60, 100);
        if (ThemeMode is not ("system" or "light" or "dark" or "Midnight" or "Forest" or "Dawn" or "Contrast" or "host")) ThemeMode = "system";

        Categories ??= new List<FeedCategory>();
        Feeds ??= new();
        var defaults = DefaultFeeds();

        // Older files only have the per-mode Feeds dictionary: migrate it into categories (once).
        foreach (var (mode, el, en) in BuiltInNames)
        {
            var id = mode.ToString();
            if (FindCategory(id) is not null) continue;
            var old = Feeds.TryGetValue(id, out var l) ? l?.Where(f => f is not null && !string.IsNullOrWhiteSpace(f.Url)).ToList() : null;
            var feeds = old is { Count: > 0 } ? old : defaults[id];
            Categories.Add(new FeedCategory
            {
                Id = id, NameEl = el, NameEn = en, BuiltIn = true,
                Feeds = feeds.Select(f => new FeedSource(f.Name, f.Url) { Enabled = f.Enabled }).ToList()
            });
        }

        Categories = Categories
            .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Id))
            .ToList();
        foreach (var c in Categories)
            c.Feeds = (c.Feeds ?? new()).Where(f => f is not null && !string.IsNullOrWhiteSpace(f.Url)).ToList();

        if (FindCategory(ActiveCategory) is null) ActiveCategory = Mode.ToString();

        // The watch list: keep the user's choices, add instruments introduced by newer versions.
        Watchlist = (Watchlist ?? new()).Where(i => i is not null && !string.IsNullOrWhiteSpace(i.Code)).ToList();
        foreach (var d in QuoteInstrument.Defaults())
            if (!Watchlist.Any(i => i.Source == d.Source && string.Equals(i.Code, d.Code, StringComparison.OrdinalIgnoreCase))) Watchlist.Add(d);
        foreach (var w in Watchlist)
        {
            w.Symbol ??= w.Code;
            w.NameEl ??= w.Symbol;
            w.NameEn ??= w.Symbol;
            w.Unit ??= "";
            w.Market ??= "";
            if (w.Source == QuoteSource.Athens && string.IsNullOrEmpty(w.Market)) w.Market = "XATH";
        }
        // Collapse duplicates saved by older settings panels. Preserve the user's enabled choice
        // if any duplicate was enabled, and keep distinct markets separate.
        Watchlist = Watchlist
            .GroupBy(i => (i.Source, Market: (i.Market ?? "").Trim().ToUpperInvariant(), Code: i.Code.Trim().ToUpperInvariant()))
            .Select(g => { var first = g.First(); first.Enabled = g.Any(i => i.Enabled); return first; })
            .ToList();
        QuoteRefreshSeconds = Math.Clamp(QuoteRefreshSeconds, 30, 3600);
        Portfolio = (Portfolio ?? new()).Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Code) && p.Quantity > 0 && p.AvgCost >= 0)
            .Select(p => { p.Currency = string.IsNullOrWhiteSpace(p.Currency) ? "EUR" : p.Currency.Trim().ToUpperInvariant(); p.Market ??= ""; return p; }).Take(500).ToList();
        PriceAlerts = (PriceAlerts ?? new()).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Code) &&
                (x.Metric == "changePercent" ? x.Threshold is >= -100 and <= 100 : x.Threshold > 0))
            .Select(x => { x.Metric = x.Metric == "changePercent" ? "changePercent" : "price"; x.RearmMargin = Math.Clamp(x.RearmMargin, 0m, 1_000_000m); x.MaxAgeMinutes = Math.Clamp(x.MaxAgeMinutes, 0, 10080); return x; }).Take(200).ToList();
        TopicWatches = (TopicWatches ?? new()).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Name))
            .Select(x => { x.Name=x.Name.Trim()[..Math.Min(80,x.Name.Trim().Length)]; x.Terms=(x.Terms ?? new()).Where(t=>t is not null && t.Trim().Length>=3).Select(t=>t.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList(); x.Region=(x.Region??"").Trim(); return x; })
            .Take(50).ToList();
        TopicWatch.EnsureStableIds(TopicWatches);
        StoryGroupAssignments = StoryGrouping.Normalize(StoryGroupAssignments);
        CorporateReturnHistories=CorporateReturnHistory.Normalize(CorporateReturnHistories);
        EconomicCancellations=EconomicCalendar.CleanCancellations(EconomicCancellations);
        // Never evict a valid watermark during config normalization. Refuse further
        // additions in the calendar transaction if the configured bound is exceeded.
        var cancelled=EconomicCancellations.ToDictionary(x=>x.Id,StringComparer.OrdinalIgnoreCase);
        EconomicEvents=EconomicCalendar.Merge(Array.Empty<EconomicEvent>(),(EconomicEvents??new()).Where(e=>e is not null&&
            !string.IsNullOrWhiteSpace(e.Id)&&(!cancelled.TryGetValue(e.Id,out var marker)||(e.Sequence??0)>marker.Revision)));
        PortfolioTransactions = (PortfolioTransactions ?? new()).Where(x => x is not null &&
            !string.IsNullOrWhiteSpace(x.InstrumentKey) && x.Units > 0 && x.Fees >= 0 && x.UnitPrice >= 0)
            .OrderBy(x=>x.When).TakeLast(5000).ToList();
        var builtIn = new HashSet<string>(Breaking.DefaultKeywords.Select(Breaking.Normalize));
        BreakingKeywords = (BreakingKeywords ?? new()).Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim())
            .Where(k => !builtIn.Contains(Breaking.Normalize(k))).Distinct(StringComparer.OrdinalIgnoreCase).Take(50).ToList();
        TextColorMode = string.Equals(TextColorMode, "fixed", StringComparison.OrdinalIgnoreCase) ? "fixed" : "auto";
        MainFontFamily = CleanFontFamily(MainFontFamily); SecondFontFamily = CleanFontFamily(SecondFontFamily); MiniFontFamily = CleanFontFamily(MiniFontFamily); MonitorFontFamily = CleanFontFamily(MonitorFontFamily);
        MainFontPercent = CleanFontPercent(MainFontPercent); SecondFontPercent = CleanFontPercent(SecondFontPercent); MiniFontPercent = CleanFontPercent(MiniFontPercent); MonitorFontPercent = CleanFontPercent(MonitorFontPercent);
        MainBarHeight = CleanBarHeight(MainBarHeight); MonitorBarHeight = CleanBarHeight(MonitorBarHeight);
        PluginFeedMaxLines = Math.Clamp(PluginFeedMaxLines, 5, 200);
        PluginFeedOrder = PluginFeedOrder is "yearAsc" or "yearDesc" ? PluginFeedOrder : "priority";
        PluginFeedCountry = (PluginFeedCountry ?? "").Trim().ToUpperInvariant() is { Length: 2 } cc && cc.All(char.IsLetter) ? cc : "";
        DisabledPluginFeeds = (DisabledPluginFeeds ?? new()).Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToList();
        BreakingSensitivity = BreakingEngine.SensitivityText(BreakingEngine.ParseSensitivity(BreakingSensitivity));
        BreakingMaxAgeMinutes = Math.Clamp(BreakingMaxAgeMinutes, 10, 1440);
        if (BarBackdrop is not ("acrylic" or "blur" or "gradient")) BarBackdrop = "acrylic";
        if (TaskbarBarBackdrop is not ("acrylic" or "blur" or "gradient")) TaskbarBarBackdrop = "blur";
        if (BarColorMode is not ("theme" or "lightblue" or "accent" or "custom")) BarColorMode = "theme";
        if (TaskbarBarColorMode is not ("taskbar" or "lightblue" or "accent" or "custom")) TaskbarBarColorMode = "taskbar";
        BreakingDurationMinutes = Math.Clamp(BreakingDurationMinutes, 1, 240);
        HazardSources = HazardSources is >= 0 and <= 15 ? HazardSources : 15;
        if (!HazardFilter.IsKnownRegion(HazardRegion)) HazardRegion = "greece";
        HazardMinMagnitude = double.IsFinite(HazardMinMagnitude) ? Math.Clamp(Math.Round(HazardMinMagnitude, 1), 2.5, 8.0) : 4.0;
        HazardMaxAgeHours = Math.Clamp(HazardMaxAgeHours, 1, 24 * 14);
        HazardRefreshMinutes = Math.Clamp(HazardRefreshMinutes, 5, 240);
        HazardKinds = (HazardKinds ?? new()).Where(k => Enum.TryParse<HazardKind>(k, out _)).Distinct().ToList();
        GreekCities.SetCustom(CustomPlaces);   // before the city ids below are checked
        CustomPlaces = GreekCities.Custom.ToList();
        if (GreekCities.Find(AlertCityId) is null) AlertCityId = "";
        LiveFeeds = LiveVideoStudio.CleanAll(LiveFeeds);
        if (!Enum.IsDefined(MainContent)) MainContent = BarContent.News;
        WeatherCities = (WeatherCities ?? new()).Where(id => GreekCities.Find(id) is not null).Distinct().ToList();
        DesktopBarShape = DesktopBarShape is "rounded" or "pill" ? DesktopBarShape : "rect";
        BarShape = BarShape is "rounded" or "pill" ? BarShape : "rect";
        MiniWeatherWidth = Math.Clamp(MiniWeatherWidth, 200, 4000);
        MiniWeatherHeight = Math.Clamp(MiniWeatherHeight, 24, 200);
        if (!Enum.IsDefined(SecondContent) || SecondContent == BarContent.Both) SecondContent = BarContent.Stocks;
        if (Position == TickerPosition.TaskbarIntegrated) SecondBarEnabled = false;
        bool Exists(string id) => FindCategory(id) is not null;
        MainSlotA = BarSpec.Clean(MainSlotA, Exists); MainSlotB = BarSpec.Clean(MainSlotB, Exists);
        SecondSlotA = BarSpec.Clean(SecondSlotA, Exists); SecondSlotB = BarSpec.Clean(SecondSlotB, Exists);
        MiniSlotA = BarSpec.Clean(MiniSlotA, Exists); MiniSlotB = BarSpec.Clean(MiniSlotB, Exists);
        MonitorBars = (MonitorBars ?? new()).Where(m => m is not null).ToList();
        foreach (var m in MonitorBars) { m.SlotA = BarSpec.Clean(m.SlotA, Exists); m.SlotB = BarSpec.Clean(m.SlotB, Exists); }
        WeatherFields = (WeatherFields ?? new()).Select(f => (f ?? "").Trim().ToLowerInvariant())
            .Where(f => f is "wind" or "humidity" or "feels" or "rain" or "cloud" or "pressure" or "gusts").Distinct().ToList();
        WidgetProfiles = WidgetStudio.CleanAll(WidgetProfiles);
        StandaloneWidgetPlacements = WidgetWindowPlacement.CleanAll(StandaloneWidgetPlacements);
        if (WidgetProfiles.TryGetValue("news", out var newsWidget) &&
            newsWidget.NewsCategoryId.Length > 0 && FindCategory(newsWidget.NewsCategoryId) is null)
            newsWidget.NewsCategoryId = ""; // deleted RSS category, revert to active
        Feeds = new(); // migrated; not written back
    }
}

/// <summary>One extra bar on a monitor other than the primary one.</summary>
public sealed class MonitorBar
{
    /// <summary>Windows device name of the screen, e.g. \.\DISPLAY2.</summary>
    public string Device { get; set; } = "";
    public bool Enabled { get; set; }
    public BarContent Content { get; set; } = BarContent.News;

    /// <summary>Same as <see cref="AppConfig.MainSlotA"/>: empty = use <see cref="Content"/>.</summary>
    public string SlotA { get; set; } = "";
    public string SlotB { get; set; } = "";

    public BarSlots Slots() => BarSpec.Resolve(SlotA, SlotB, Content, false);
}
