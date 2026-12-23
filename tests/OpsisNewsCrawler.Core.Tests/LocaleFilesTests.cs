using System.Text.Json;
using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

/// <summary>Every shipped language file must be valid JSON with the same keys as English (a broken file silently turns the UI into raw keys).</summary>
public sealed class LocaleFilesTests
{
    private static readonly string[] Codes = { "ar", "de", "el", "en", "es", "fr", "hi", "it", "ja", "ko", "pt", "ru", "tr", "zh" };

    private static Dictionary<string, string> Load(string code)
    {
        using var stream = typeof(Loc).Assembly.GetManifestResourceStream($"OpsisNewsCrawler.Locales.{code}.json")
                           ?? throw new InvalidOperationException($"locale {code} is not embedded");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    [Theory]
    [InlineData("ar")] [InlineData("de")] [InlineData("el")] [InlineData("en")] [InlineData("es")] [InlineData("fr")] [InlineData("hi")]
    [InlineData("it")] [InlineData("ja")] [InlineData("ko")] [InlineData("pt")] [InlineData("ru")] [InlineData("tr")] [InlineData("zh")]
    public void LanguageFileIsValidAndComplete(string code)
    {
        var en = Load("en");
        var other = Load(code);
        Assert.DoesNotContain(en.Keys, k => !other.ContainsKey(k));
        Assert.DoesNotContain(other, kv => string.IsNullOrWhiteSpace(kv.Value));
    }

    [Fact]
    public void AllWidgetStringsExistInEveryEmbeddedLanguage()
    {
        var required = new[] { "widget.hostPlacement", "widget.standalonePlacement", "widget.preview", "widget.select", "widget.showPreview", "widget.closePreview", "widget.breakingDisabled", "widget.empty", "widget.applyProfile", "widget.profiles", "widget.activeCategory", "widget.category", "widget.categoryNote", "widget.watchedOnly", "widget.watchedNote", "widget.headlines", "widget.context", "widget.gallery", "widget.marketCards", "widget.weatherCards", "widget.showSource", "widget.historyTime", "widget.showTime", "widget.layout", "widget.maxRows", "widget.textSize", "widget.hostAccent", "widget.preset.newsroom", "widget.preset.financial", "widget.preset.weather-hazards", "widget.preset.greece-today", "widget.preset.readable", "widget.title.history", "widget.banner", "widget.futures", "widget.reportedTime", "widget.lastReported", "widget.relatedReports", "widget.feed", "widget.galleryName" };
        foreach (var language in Codes)
        {
            var values = Load(language);
            Assert.All(required, key => Assert.False(string.IsNullOrWhiteSpace(values[key]), language + ":" + key));
        }
    }

    [Fact]
    public void EveryBreakingEvidenceAndLiveControlIsTranslated()
    {
        var required = new[] { "evidence.groups", "evidence.none", "evidence.select", "evidence.caveat", "evidence.title", "evidence.note", "evidence.all", "evidence.two", "evidence.fewer", "evidence.filter", "evidence.refresh", "evidence.explain", "evidence.rankNote", "evidence.priority", "evidence.region", "evidence.keywords", "evidence.sample", "evidence.preview", "evidence.noStreams", "evidence.duplicate", "evidence.score", "evidence.penalty.opinion", "evidence.penalty.past", "evidence.penalty.schedule", "evidence.penalty.clickbait", "evidence.penalty.sports-showbiz", "evidence.penalty.question", "evidence.penalty.source-muted", "evidence.penalty.topic-muted", "evidence.penalty.rejected" };
        foreach (var language in Codes)
        {
            var values = Load(language);
            Assert.All(required, key => Assert.False(string.IsNullOrWhiteSpace(values[key]), language + ":" + key));
            Assert.Contains("{0}", values["evidence.groups"]);
            Assert.Contains("{0}", values["evidence.score"]);
            Assert.Contains("{1}", values["evidence.score"]);
        }
    }

    [Fact]
    public void AllSavedArticleControlsAndMessagesAreTranslated()
    {
        var required = new[] { "saved.search", "saved.searchA11y", "saved.sort", "saved.newest", "saved.oldest", "saved.bySource", "saved.byTitle", "saved.sourceFilter", "saved.allSources", "saved.savedDate", "saved.allDates", "saved.last7", "saved.last30", "saved.clear", "saved.reset", "saved.deselect", "saved.copy", "saved.noLinks", "saved.copied", "saved.clipboard", "saved.reload", "saved.synced", "saved.reloadFailed", "saved.actions", "saved.backup", "saved.import", "saved.backupSaved", "saved.backupFailed", "saved.mergeConfirm", "saved.mergeResult", "saved.importFailed", "saved.backupSelected", "saved.noArticles", "saved.saved", "saved.exportBookmarks", "saved.selectExport", "saved.exported", "saved.exportFailed", "saved.archive", "saved.filters", "saved.removeConfirm", "saved.removeFailed", "saved.noSource", "saved.count" };
        foreach (var language in Codes)
        {
            var values = Load(language);
            Assert.All(required, key => Assert.False(string.IsNullOrWhiteSpace(values[key]), language + ":" + key));
            Assert.Contains("{0}", values["saved.mergeConfirm"]);
            Assert.Contains("{1}", values["saved.mergeResult"]);
            Assert.Contains("{2}", values["saved.mergeResult"]);
            Assert.Contains("{0}", values["saved.count"]);
            Assert.Contains("{1}", values["saved.count"]);
        }
    }

    [Fact]
    public void TopicAlertAndPortfolioControlsAreTranslated()
    {
        var required = new[] { "settingsR5.topics", "settingsR5.topicNote", "settingsR5.terms", "settingsR5.region", "settingsR5.addTopic", "settingsR5.requireTopic", "settingsR5.topicLimit", "settingsR5.nameLimit", "settingsR5.topicAdded", "settingsR5.remove", "settingsR5.topicRemoved", "settingsR5.insights", "settingsR5.insightNote", "settingsR5.price", "settingsR5.change", "settingsR5.margin", "settingsR5.age", "settingsR5.badMargin", "settingsR5.duplicateRule", "settingsR5.migrate", "settingsR5.overlap", "settingsR5.ledgerOverlap", "settingsR5.migrateConfirm", "settingsR5.migrateFailed", "settingsR5.removeHolding", "settingsR5.saveFailed" };
        foreach (var language in Codes)
        {
            var values = Load(language);
            Assert.All(required, key => Assert.False(string.IsNullOrWhiteSpace(values[key]), language + ":" + key));
            Assert.Contains("{0}", values["settingsR5.removeHolding"]);
        }
    }

    [Fact]
    public void IntelligenceNavigationResourcesExistInEveryLanguage()
    {
        var required = new[] { "intelR5.title", "intelR5.event", "intelR5.source", "intelR5.feed", "intelR5.timeline", "intelR5.clusters", "intelR5.trades", "intelR5.calendar", "intelR5.allClusters", "intelR5.multiGroups", "intelR5.oneGroup", "intelR5.refresh", "intelR5.dailyHtml", "intelR5.weeklyHtml", "intelR5.allNews", "intelR5.watchedNews", "intelR5.digestScope", "intelR5.endingDate", "intelR5.importCalendar", "intelR5.compareSources", "intelR5.addTrade", "intelR5.portfolio", "intelR5.charts", "intelR5.searchNews", "intelR5.storyTimeline", "intelR5.focus", "intelR5.analytics", "intelR5.topicFilter", "intelR5.details" };
        foreach (var language in Codes)
        {
            var values = Load(language);
            Assert.All(required, key => Assert.False(string.IsNullOrWhiteSpace(values[key]), language + ":" + key));
        }
    }

    [Fact]
    public void EconomicCalendarControlsAndDiagnosticsExistInEveryLanguage()
    {
        var required = new[] { "econR5.updateBls", "econR5.updateEuro", "econR5.freeDiv", "econR5.athens", "econR5.autoOff", "econR5.hourly", "econR5.hourlyBoth", "econR5.hourlyDiv", "econR5.hourlyAll", "econR5.autoLabel", "econR5.nextDays", "econR5.previousDays", "econR5.allImpact", "econR5.level", "econR5.backup", "econR5.related", "econR5.export", "econR5.allCountries", "econR5.noEvents", "econR5.imported", "econR5.noRelated", "econR5.importTrusted", "econR5.downloading", "econR5.releases", "econR5.refused", "econR5.downloadFailed" };
        foreach (var language in Codes)
        {
            var values = Load(language);
            Assert.All(required, key => Assert.False(string.IsNullOrWhiteSpace(values[key]), language + ":" + key));
            Assert.Contains("{0}", values["econR5.nextDays"]);
            Assert.Contains("{0}", values["econR5.releases"]);
            Assert.Contains("{1}", values["econR5.releases"]);
            Assert.Contains("{2}", values["econR5.releases"]);
        }
    }

    [Fact]
    public void IntelligenceDetailResourcesExistAndFormatAcrossAllLanguages()
    {
        var required = new[] { "intelDetail.reports", "intelDetail.emerging", "intelDetail.coverage", "intelDetail.ledger", "intelDetail.ledgerInvalid", "intelDetail.count", "intelDetail.closed", "intelDetail.valuationMissing", "intelDetail.valuation", "intelDetail.delayed", "intelDetail.denial", "intelDetail.numbers", "intelDetail.origin", "intelDetail.same", "intelDetail.allTopics", "intelDetail.selectCluster", "intelDetail.timelineTimes", "intelDetail.weekly", "intelDetail.daily", "intelDetail.watched", "intelDetail.exportDaily", "intelDetail.exportMedia", "intelDetail.playlistSaved" };
        foreach (var language in Codes)
        {
            var values = Load(language);
            Assert.All(required, key => Assert.False(string.IsNullOrWhiteSpace(values[key]), language + ":" + key));
            foreach (var key in required)
            {
                var wanted = System.Text.RegularExpressions.Regex.Matches(Load("en")[key], @"\{\d+\}").Select(m=>m.Value).OrderBy(x=>x).ToArray();
                var actual = System.Text.RegularExpressions.Regex.Matches(values[key], @"\{\d+\}").Select(m=>m.Value).OrderBy(x=>x).ToArray();
                Assert.Equal(wanted, actual);
                var formatted = string.Format(values[key], Enumerable.Range(0,8).Select(i=>(object)$"ARG{i}").ToArray());
                Assert.DoesNotContain(System.Text.RegularExpressions.Regex.Matches(formatted, @"\{\d+\}").Cast<System.Text.RegularExpressions.Match>(), _ => true);
            }
        }
    }

    [Fact]
    public void DividendDialogResourcesExistInEveryLanguage()
    {
        var required = new[] { "dividendR5.title", "dividendR5.exDate", "dividendR5.fetch", "dividendR5.usDate", "dividendR5.note", "dividendR5.outsideWindow", "dividendR5.cooldown", "dividendR5.declared", "dividendR5.refused", "dividendR5.failed", "dividendR5.saveFailed" };
        foreach (var language in Codes)
        {
            var values = Load(language);
            Assert.All(required, key => Assert.False(string.IsNullOrWhiteSpace(values[key]), language + ":" + key));
            Assert.Contains("{0}", values["dividendR5.declared"]);
        }
    }

    [Fact]
    public void AnalyticsNavigationResourcesExistInEveryLanguage()
    {
        var required = new[] { "analyticsR5.people", "analyticsR5.relations", "analyticsR5.coverage", "analyticsR5.trend", "analyticsR5.geography", "analyticsR5.mosaic", "analyticsR5.heatmap", "analyticsR5.risk", "analyticsR5.allocation", "analyticsR5.moves", "analyticsR5.calendar", "analyticsR5.archive", "analyticsR5.changes", "analyticsR5.indicators", "analyticsR5.fetchBls", "analyticsR5.fetchEuro", "analyticsR5.usCpi", "analyticsR5.usJobs", "analyticsR5.euInflation", "analyticsR5.euJobs", "analyticsR5.series", "analyticsR5.search", "analyticsR5.benchmark", "analyticsR5.all", "analyticsR5.item", "analyticsR5.figures", "analyticsR5.results", "analyticsR5.period", "analyticsR5.archiveToggle", "analyticsR5.savedFailed", "analyticsR5.notEnough", "analyticsR5.noPrice", "analyticsR5.noChange" };
        foreach (var language in Codes)
        {
            var values = Load(language);
            Assert.All(required, key => Assert.False(string.IsNullOrWhiteSpace(values[key]), language + ":" + key));
        }
    }

    [Fact]
    public void AnalyticsDetailsFormatInAllLanguages()
    {
        var required = new[] { "analyticsDetail.disclaimer", "analyticsDetail.names", "analyticsDetail.shared", "analyticsDetail.termPrompt", "analyticsDetail.termCounts", "analyticsDetail.geographyNote", "analyticsDetail.heatNote", "analyticsDetail.forecast", "analyticsDetail.previous", "analyticsDetail.revised", "analyticsDetail.calendarNote", "analyticsDetail.monthNote", "analyticsDetail.archiveOff", "analyticsDetail.was", "analyticsDetail.changesNote", "analyticsDetail.samples", "analyticsDetail.volatility", "analyticsDetail.drawdown", "analyticsDetail.benchmark", "analyticsDetail.riskNote", "analyticsDetail.currency", "analyticsDetail.twr", "analyticsDetail.allocationNote", "analyticsDetail.near", "analyticsDetail.movesNote", "analyticsDetail.cpi", "analyticsDetail.jobs", "analyticsDetail.hicp", "analyticsDetail.euJobs", "analyticsDetail.index", "analyticsDetail.fetchPrompt", "analyticsDetail.fetching", "analyticsDetail.fetchFailed" };
        var english = Load("en");
        foreach (var language in Codes)
        {
            var values = Load(language);
            foreach (var key in required)
            {
                Assert.False(string.IsNullOrWhiteSpace(values[key]), language + ":" + key);
                var wanted = System.Text.RegularExpressions.Regex.Matches(english[key], @"\{\d+\}").Select(m=>m.Value).OrderBy(x=>x).ToArray();
                var actual = System.Text.RegularExpressions.Regex.Matches(values[key], @"\{\d+\}").Select(m=>m.Value).OrderBy(x=>x).ToArray();
                Assert.Equal(wanted, actual);
                var formatted = string.Format(values[key], "ARG0", "ARG1", "ARG2");
                Assert.DoesNotMatch(@"\{\d+\}", formatted);
            }
        }
    }

    [Fact]
    public void StoryGroupingControlsExistInAllLanguages()
    {
        var required=Load("en").Keys.Where(k=>k.StartsWith("storyR5.",StringComparison.Ordinal)).ToArray();
        Assert.Equal(16,required.Length);
        foreach(var language in Codes)
        {
            var values=Load(language);
            Assert.All(required,key=>Assert.False(string.IsNullOrWhiteSpace(values[key]),language+":"+key));
            Assert.Contains("{0}",values["storyR5.evidenceCaution"]);
        }
    }

    [Fact]
    public void EveryLanguageIsCovered() => Assert.Equal(14, Codes.Length);

    [Theory]
    [InlineData("ar")] [InlineData("de")] [InlineData("el")] [InlineData("en")] [InlineData("es")] [InlineData("fr")] [InlineData("hi")]
    [InlineData("it")] [InlineData("ja")] [InlineData("ko")] [InlineData("pt")] [InlineData("ru")] [InlineData("tr")] [InlineData("zh")]
    public void PlaceholdersMatchEnglish(string code)
    {
        var en = Load("en");
        var other = Load(code);
        foreach (var (key, text) in en)
        {
            var wanted = Enumerable.Range(0, 4).Where(i => text.Contains("{" + i + "}")).ToArray();
            var got = Enumerable.Range(0, 4).Where(i => other[key].Contains("{" + i + "}")).ToArray();
            Assert.True(wanted.SequenceEqual(got), $"{code}:{key} placeholders differ");
        }
    }

    // GearWin-style gate: every explicitly numbered release heading must be in each localized in-app history.
    [Fact]
    public void EveryChangelogVersionAppearsInEveryLocalizedHistory()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "CHANGELOG.md"))) root = root.Parent;
        Assert.NotNull(root);
        var changelog = File.ReadAllText(Path.Combine(root!.FullName, "CHANGELOG.md"));
        var releases = System.Text.RegularExpressions.Regex.Matches(changelog,
            @"(?m)^#{2,3} (\d+\.\d+\.\d+)(?![\d.])").Select(m => m.Groups[1].Value).Distinct().ToArray();
        Assert.Contains("0.30.0", releases);
        Assert.True(releases.Length > 40);
        foreach (var lang in Codes)
        {
            var history = Load(lang)["history.text"];
            foreach (var release in releases)
                Assert.Matches(@"(?m)^" + System.Text.RegularExpressions.Regex.Escape(release) + @"(?![\d.])", history);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(history, @"(?m)^0\.30\.0(?![\d.])"));
        }
    }

    // Keys that are legitimately the same in every language (product name and technical names).
    private static readonly HashSet<string> SameEverywhere = new() { "app.name", "dep.dotnet", "fmt.monitor", "note.hostTheme", "hazard.range" };

    [Theory]
    [InlineData("ar")] [InlineData("de")] [InlineData("es")] [InlineData("fr")] [InlineData("hi")] [InlineData("it")]
    [InlineData("ja")] [InlineData("ko")] [InlineData("pt")] [InlineData("ru")] [InlineData("tr")] [InlineData("zh")]
    public void NoEnglishTextLeftInOtherLanguages(string code)
    {
        var en = Load("en");
        var other = Load(code);
        var untranslated = en.Where(kv => kv.Value.Length > 12 && kv.Value.Any(char.IsLetter) && other[kv.Key] == kv.Value && !SameEverywhere.Contains(kv.Key)).Select(kv => kv.Key).ToList();
        Assert.True(untranslated.Count == 0, $"{code}: still English: {string.Join(", ", untranslated)}");
    }
}
