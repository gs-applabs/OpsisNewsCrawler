using System.Text.Json;
using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Windows;
using Xunit;

namespace OpsisNewsCrawler.Plugin.Tests;

public sealed class AboutInformationTests
{
    [Fact]
    public void GuideCoversEveryFunctionalPageAndUsesExistingLocalizedKeys()
    {
        Assert.Equal(17, AboutTexts.GuidePages.Count);
        Assert.Equal(17, AboutTexts.GuidePages.Select(p => p.Page).Distinct().Count());
        var breaking = Assert.Single(AboutTexts.GuidePages.Where(p => p.Page == "tab.breaking"));
        foreach (var key in new[] { "evidence.title", "evidence.note", "evidence.filter", "evidence.refresh", "evidence.explain", "evidence.caveat", "evidence.rankNote", "evidence.priority", "evidence.region", "evidence.keywords", "evidence.sample", "evidence.preview", "menu.openArticle" })
            Assert.Contains(key, breaking.Features);
        Assert.Contains("note.weather", Assert.Single(AboutTexts.GuidePages.Where(p => p.Page == "pk.weather.flow")).Features);
        foreach (var code in new[] { "ar", "de", "el", "en", "es", "fr", "hi", "it", "ja", "ko", "pt", "ru", "tr", "zh" })
        {
            using var stream = typeof(Loc).Assembly.GetManifestResourceStream($"OpsisNewsCrawler.Locales.{code}.json");
            Assert.NotNull(stream);
            var locale = JsonSerializer.Deserialize<Dictionary<string, string>>(stream!)!;
            foreach (var page in AboutTexts.GuidePages)
                foreach (var key in page.Features.Prepend(page.Page).Prepend(page.Group))
                    Assert.True(locale.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"{code}: {key}");
            Assert.DoesNotContain("Copyright (c)", locale["license.text"]);
        }
    }

    [Fact]
    public void CalendarClassificationAndCandidateHelpHaveAllFourteenTranslations()
    {
        var keys = new[] { "calendar.import.metadata", "calendar.import.source", "calendar.import.country",
            "calendar.import.category", "calendar.category.all", "calendar.category.other", "calendar.category.macro",
            "calendar.category.results", "calendar.category.ex", "calendar.category.pay", "calendar.import.cancel",
            "guide.calendar.candidate", "history.candidate" };
        var guides = new HashSet<string>();
        var histories = new HashSet<string>();
        foreach (var code in new[] { "ar", "de", "el", "en", "es", "fr", "hi", "it", "ja", "ko", "pt", "ru", "tr", "zh" })
        {
            using var stream = typeof(Loc).Assembly.GetManifestResourceStream($"OpsisNewsCrawler.Locales.{code}.json");
            Assert.NotNull(stream);
            var locale = JsonSerializer.Deserialize<Dictionary<string, string>>(stream!)!;
            foreach (var key in keys)
                Assert.True(locale.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"{code}: {key}");
            Assert.True(guides.Add(locale["guide.calendar.candidate"]), $"Duplicate guide: {code}");
            Assert.True(histories.Add(locale["history.candidate"]), $"Duplicate history: {code}");
        }
    }

    [Fact]
    public void DetailedUserGuideIncludesCurrentAndPreviouslyUndocumentedFeaturesInEveryLanguage()
    {
        Assert.Equal(4, AboutTexts.DetailedGuideSections.Count);
        Assert.Equal(4, AboutTexts.DetailedGuideSections.Select(s => s.Body).Distinct().Count());
        var original=Loc.Language;
        try
        {
            foreach(var code in new[]{"ar","de","el","en","es","fr","hi","it","ja","ko","pt","ru","tr","zh"})
            {
                using var stream=typeof(Loc).Assembly.GetManifestResourceStream($"OpsisNewsCrawler.Locales.{code}.json");
                Assert.NotNull(stream);
                var locale=JsonSerializer.Deserialize<Dictionary<string,string>>(stream!)!;
                Loc.SetLanguage(code);
                foreach(var section in AboutTexts.DetailedGuideSections)
                {
                    Assert.True(locale.TryGetValue(section.Title,out var title),$"{code}: {section.Title}");
                    Assert.True(locale.TryGetValue(section.Body,out var body),$"{code}: {section.Body}");
                    Assert.True(body!.Length>100,$"{code}: {section.Body} incomplete");
                    Assert.Contains(title+"\n"+body,AboutTexts.Guide);
                }
                Assert.Contains("0.33.0",AboutTexts.Guide);
                Assert.Contains("0.33.0",AboutTexts.History);
                Assert.Contains("0.7.0",locale["history.candidate"]);
                Assert.DoesNotContain("0.6.1",locale["history.candidate"]);
                Assert.Contains("kombos-local",AboutTexts.Guide);
                Assert.Contains("JSON/ICS",AboutTexts.Guide);
                Assert.Contains(locale["analyticsR5.risk"],AboutTexts.NavigationGuide);
                Assert.Contains(locale["widget.openWindow"],AboutTexts.NavigationGuide);
            }
        }
        finally{Loc.SetLanguage(original);}
    }

    [Fact]
    public void DisplayedLicenseIncludesExactCanonicalRepositoryText()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "LICENSE"))) root = root.Parent;
        Assert.NotNull(root);
        var expected = File.ReadAllText(Path.Combine(root!.FullName, "LICENSE")).Trim();
        Assert.EndsWith(expected, AboutTexts.License);
        Assert.Contains("Copyright (c) 2026 gs-applabs", AboutTexts.License);
        Assert.DoesNotContain("Copyright (c) 2026 Opsis Team", AboutTexts.License);
    }
}
