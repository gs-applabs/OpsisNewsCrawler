using System.Text.Json;
using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class AppConfigTests
{
    [Fact]
    public void PortableSettingsExcludeCredentialsAndConsentWithoutMutatingLocalConfig()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "portable.json");
            var config = new AppConfig
            {
                AiKeyProtected = "fixture-direct", KombosTokenProtected = "fixture-kombos",
                AiModel = KombosAssistant.Local, KombosGatewayPort = 8421, AiShareData = true
            };
            config.WritePortableSettings(path);
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var name in new[] { nameof(AppConfig.AiKeyProtected), nameof(AppConfig.KombosTokenProtected),
                nameof(AppConfig.AiModel), nameof(AppConfig.KombosGatewayPort) })
            {
                Assert.False(json.RootElement.TryGetProperty(name, out _));
                Assert.True(AppConfig.IsLocalAiSetting(name));
            }
            Assert.False(json.RootElement.GetProperty(nameof(AppConfig.AiShareData)).GetBoolean());
            Assert.Equal("fixture-direct", config.AiKeyProtected);
            Assert.Equal("fixture-kombos", config.KombosTokenProtected);
            Assert.Equal(KombosAssistant.Local, config.AiModel);
            Assert.True(config.AiShareData);
        }
        finally { Directory.Delete(dir, true); }
    }


    [Fact]
    public void LegacyEnabledGatewayMigratesWithoutDirectFallbackOrFinancialConsent()
    {
        var path = Path.Combine(Path.GetTempPath(), $"opsis-gateway-{Guid.NewGuid():N}.json");
        try
        {
            const string legacy = """{"AiGatewayEnabled":true,"AiGatewayTokenProtected":"fixture-encrypted","AiGatewayPort":8421,"AiKeyProtected":"fixture-direct","AiShareData":true}""";
            File.WriteAllText(path, legacy);
            var config = AppConfig.Load(path);
            Assert.Equal(KombosAssistant.Auto, config.AiModel);
            Assert.Equal("fixture-encrypted", config.KombosTokenProtected);
            Assert.Equal(8421, config.KombosGatewayPort);
            Assert.Equal("fixture-direct", config.AiKeyProtected);
            Assert.False(config.AiShareData);
            Assert.Equal(legacy, File.ReadAllText(path));
            Assert.False(KombosAssistant.IsRoute(AppConfig.ReadForImport(path).AiModel));
            Assert.True(config.TrySave(path));
            Assert.Equal(KombosAssistant.Auto, AppConfig.Load(path).AiModel);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void LegacyGatewayNeverOverridesExplicitCanonicalCredentialsOrLocalRoute()
    {
        var path = Path.Combine(Path.GetTempPath(), $"opsis-gateway-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """{"AiGatewayEnabled":true,"AiGatewayTokenProtected":"legacy","AiGatewayPort":8421,"AiModel":"kombos-local","KombosTokenProtected":"","KombosGatewayPort":0,"AiShareData":true}""");
            var config = AppConfig.Load(path);
            Assert.Equal(KombosAssistant.Local, config.AiModel);
            Assert.Empty(config.KombosTokenProtected);
            Assert.Equal(0, config.KombosGatewayPort);
            Assert.False(config.AiShareData);
            Assert.True(AppConfig.IsLocalAiSetting("AiGatewayTokenProtected"));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Load_ClampsNewsAgeAndKeepsNewestFirstPreference()
    {
        var path = Path.Combine(Path.GetTempPath(), $"opsis-config-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(new AppConfig
            {
                NewsMaxAgeHours = 9999,
                NewsSortNewestFirst = true
            }));
            var config = AppConfig.Load(path);
            Assert.Equal(720, config.NewsMaxAgeHours);
            Assert.True(config.NewsSortNewestFirst);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Load_NormalizesMutedKeywordsAndLimitsCount()
    {
        var path = Path.Combine(Path.GetTempPath(), $"opsis-config-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(new AppConfig { MutedNewsKeywords = new() { " sport ", "sport", "", "politics" } }));
            var config = AppConfig.Load(path);
            Assert.Equal(new[] { "sport", "politics" }, config.MutedNewsKeywords);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Load_NormalizesAthensMarketAndCollapsesDuplicateWatchlistEntries()
    {
        var path = Path.Combine(Path.GetTempPath(), $"opsis-config-{Guid.NewGuid():N}.json");
        try
        {
            var duplicateA = new QuoteInstrument(QuoteSource.Athens, "GRS003003035", "ETE", "ETE", "ETE", "€", false);
            var duplicateB = new QuoteInstrument(QuoteSource.Athens, "grs003003035", "ETE", "ETE", "ETE", "€", true);
            File.WriteAllText(path, JsonSerializer.Serialize(new AppConfig { Watchlist = new() { duplicateA, duplicateB } }));
            var config = AppConfig.Load(path);
            var ete = config.Watchlist.Where(x => x.Source == QuoteSource.Athens && x.Code.Equals("GRS003003035", StringComparison.OrdinalIgnoreCase)).ToList();
            var instrument = Assert.Single(ete);
            Assert.Equal("XATH", instrument.Market);
            Assert.True(instrument.Enabled);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

public sealed class BarSpeedConfigTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(-5, 0)]
    [InlineData(5, 10)]
    [InlineData(60, 60)]
    [InlineData(9999, 400)]
    public void SpeedIsZeroOrWithinTheLimits(int input, int expected) => Assert.Equal(expected, AppConfig.CleanSpeed(input));

    [Fact]
    public void SavedSpeedsAreCleanedOnLoad()
    {
        var path = Path.Combine(Path.GetTempPath(), $"opsis-speed-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new AppConfig { ScrollSpeed = 80, MainSpeedB = 3, SecondSpeed = 120, SecondSpeedB = -1, MiniSpeed = 9999, MonitorSpeed = 40 }));
            var c = AppConfig.Load(path);
            Assert.Equal(80, c.ScrollSpeed);
            Assert.Equal(10, c.MainSpeedB);
            Assert.Equal(120, c.SecondSpeed);
            Assert.Equal(0, c.SecondSpeedB);
            Assert.Equal(400, c.MiniSpeed);
            Assert.Equal(0, c.MiniSpeedB);
            Assert.Equal(40, c.MonitorSpeed);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void TrySave_ReportsFailureSoCallersCanRollBack()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"opsis-trysave-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var good = Path.Combine(dir, "config.json");
            Assert.True(new AppConfig().TrySave(good));
            Assert.True(File.Exists(good));
            // the parent "folder" is a file: the write cannot succeed, and it must not throw
            var blocker = Path.Combine(dir, "blocker");
            File.WriteAllText(blocker, "x");
            Assert.False(new AppConfig().TrySave(Path.Combine(blocker, "config.json")));
            new AppConfig().Save(Path.Combine(blocker, "config.json"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
