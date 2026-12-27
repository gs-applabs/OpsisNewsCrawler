using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

/// <summary>The Help / Instructions / Version history / License texts, in the language of the UI (see locale files).</summary>
public static class AboutTexts
{
    public const string Version = "0.33.0";

    public static string HelpTitle => Loc.T("tab.help") + " / " + Loc.T("tab.instructions");

    // Navigation labels come from the same locale keys as the real settings pages.
    public static IReadOnlyList<(string Group, string Page, string[] Features)> GuidePages { get; } =
        new (string, string, string[])[]
        {
            ("pk.settings", "pk.general", new[] { "desc.barsEnabled", "lbl.language", "lbl.refresh", "card.performance", "energy.label", "diag.button", "card.backup", "settings.export", "settings.import", "desc.startWithWindows", "pk.hot.key.ctrl.alt", "chk.hoverPause", "chk.pauseOther", "chk.icons", "chk.preview", "desc.hideRead", "btn.resetRead", "btn.openLog" }),
            ("tab.bars", "tab.position", new[] { "card.defaultBar", "lbl.position", "card.custom", "btn.moveMouse", "chk.followTaskbar", "chk.reserve", "desc.tbAuto", "lbl.tbLeft", "lbl.tbRight" }),
            ("tab.bars", "nav.barContent", new[] { "card.mainBar", "card.secondBar", "pk.split.in.the.middle", "note.secondBarBlocked", "lbl.speed", "speed.card" }),
            ("tab.bars", "pk.desktop.bar", new[] { "pk.show.a.bar.on", "lbl.miniShape", "lbl.width", "lbl.height", "chk.miniOnTop", "chk.miniWhenHidden", "btn.centerDesktop" }),
            ("tab.bars", "card.monitors", new[] { "note.monitors", "note.noOtherMonitor" }),
            ("tab.bars", "tab.look", new[] { "lbl.theme", "lbl.barColor", "lbl.barBackdrop", "lbl.taskbarBarColor", "lbl.taskbarBackdrop", "note.taskbarMaterial", "lbl.transparency", "chk.themeAccent", "chk.edgeFade", "lbl.windowOpacity" }),
            ("tab.bars", "nav.widgetStudio", new[] { "guide.widgets", "widget.profiles", "widget.applyProfile", "widget.preview", "widget.openWindow", "widget.hostPlacement", "widget.standalonePlacement", "widget.watchedOnly" }),
            ("nav.news", "pk.news.flow", new[] { "lbl.categories", "lbl.sites", "lbl.addSite", "lbl.presets", "pk.test", "pk.test.all", "pk.import.opml", "pk.export.opml", "pk.maximum.story.age.hours", "pk.newest.stories.first", "pk.only.news.about.my", "pk.mute.words.phrases.separate" }),
            ("nav.news", "tab.readLater", new[] { "note.readLater", "btn.open", "btn.removeFeed" }),
            ("nav.news", "tab.breaking", new[] { "lbl.keywords", "lbl.maxAge", "lbl.duration", "desc.breakingSound", "breaking.sensitivity", "breaking.forget", "card.live", "btn.testBreaking", "pk.severe.weather.in.my", "pk.automatic.warning.from.the", "evidence.title", "evidence.note", "evidence.filter", "evidence.refresh", "evidence.explain", "evidence.caveat", "evidence.rankNote", "evidence.priority", "evidence.region", "evidence.keywords", "evidence.sample", "evidence.preview", "menu.openArticle" }),
            ("nav.news", "nav.intelligence", new[] { "guide.intelligence", "nav.openIntelligence", "settingsR5.topicNote", "settingsR5.topicNotifyNote", "storyR5.merge", "storyR5.split", "storyR5.reset", "settingsR5.insightNote", "analyticsR5.people", "analyticsR5.relations", "analyticsR5.coverage", "analyticsR5.trend", "analyticsR5.geography", "analyticsR5.mosaic", "analyticsR5.archive", "analyticsR5.changes" }),
            ("nav.data", "pk.markets.flow", new[] { "card.athens", "card.shares", "card.currency", "card.crypto", "card.history", "pk.price.alerts", "pk.price.source.status", "btn.openPortfolio", "btn.openAnalysis", "chk.yahooHistory", "analysis.tab.chart", "analysis.bollinger", "analysis.tab.backtest", "analysis.tab.mood", "analysis.tab.fear", "analysis.tab.ai", "analyticsR5.heatmap", "analyticsR5.risk", "analyticsR5.allocation", "analyticsR5.moves", "analyticsR5.calendar", "analyticsR5.indicators", "dividendR5.note", "ai.introGateway", "ai.gatewayRouteNotice", "ai.privacyGateway" }),
            ("nav.data", "pk.weather.flow", new[] { "geo.card", "note.weather", "geo.search", "geo.add", "world.note", "pk.details.shown", "pk.click.a.city.on", "pk.the.map.openstreetmap.needs" }),
            ("nav.data", "hazard.flow", new[] { "hazard.region", "hazard.kinds", "hazard.src", "hazard.minmag", "hazard.refresh", "hazard.icon" }),
            ("nav.data", "history.flow", new[] { "history.card", "history.preview", "history.options", "history.maxLines", "history.order", "history.country", "history.addToBar" }),
            ("pk.information", "tab.updates", new[] { "chk.autoUpdate", "note.updates", "upd.notifyTitle", "btn.checkNow", "btn.installUpdate", "btn.openPage" }),
            ("pk.information", "tab.dependencies", new[] { "dep.dotnet", "dep.webview2", "btn.installDep" })
        };

    public static string NavigationGuide => string.Join("\n\n", GuidePages.Select(p =>
        Loc.T(p.Group) + " → " + Loc.T(p.Page) + "\n" +
        string.Join("\n", p.Features.Select(k => "• " + Loc.T(k)))));

    // Practical help for features introduced across the R4.1/R4.5/R5 work, not just
    // this release. Titles use the actual navigation labels in the active language.
    public static IReadOnlyList<(string Title, string Body)> DetailedGuideSections { get; } =
        Array.AsReadOnly(new (string, string)[]
        {
            ("nav.intelligence", "guide.r5.news"),
            ("pk.markets.flow", "guide.r5.markets"),
            ("analyticsR5.calendar", "guide.r5.calendar"),
            ("nav.widgetStudio", "guide.r5.system")
        });

    public static string DetailedGuide => string.Join("\n\n", DetailedGuideSections.Select(section =>
        Loc.T(section.Title) + "\n" + Loc.T(section.Body)));

    public static string Guide => HelpTitle + " — " + Version + "\n\n" + Loc.T("history.candidate") +
        "\n\n" + DetailedGuide + "\n\n" + NavigationGuide + "\n\n" + Instructions + "\n\n" + Help;

    public static string Help => Loc.T("help.text");
    public static string Instructions => Loc.T("instructions.text");
    public static string History => Loc.T("history.candidate") + "\n\n" + Loc.T("history.text");
    // The repository LICENSE is the single source of the legal text, not fourteen copies.
    private static readonly Lazy<string> LegalText = new(() =>
    {
        using var stream = typeof(AboutTexts).Assembly.GetManifestResourceStream("OpsisNewsCrawler.LICENSE")
            ?? throw new InvalidOperationException("Embedded LICENSE missing");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    });

    public static string License => Loc.T("license.text") + "\n\n" + LegalText.Value;
}
