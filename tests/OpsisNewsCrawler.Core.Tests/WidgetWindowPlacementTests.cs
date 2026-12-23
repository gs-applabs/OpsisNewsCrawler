using System.Drawing;
using System.Text.Json;
using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class WidgetWindowPlacementTests
{
    private static readonly Rectangle Primary = new(0, 0, 1920, 1040);
    private static readonly Rectangle Left = new(-1280, 0, 1280, 984);
    private static readonly Size Default = new(420, 400);

    [Fact]
    public void ExistingNegativeCoordinateMonitorIsPreserved()
    {
        var saved = new WidgetWindowPlacement(-1100, 80, 500, 300);
        Assert.Equal(new Rectangle(-1100, 80, 500, 300),
            WidgetWindowPlacement.Resolve(saved, new[] { Primary, Left }, Default));
    }

    [Fact]
    public void MissingMonitorReopensCenteredAndEntirelyVisible()
    {
        var saved = new WidgetWindowPlacement(-1100, 80, 500, 300);
        var bounds = WidgetWindowPlacement.Resolve(saved, new[] { Primary }, Default);
        Assert.Equal(new Rectangle(710, 370, 500, 300), bounds);
        Assert.True(Primary.Contains(bounds));
    }

    [Fact]
    public void PartiallyOffscreenWindowIsClampedAndOversizeIsReduced()
    {
        var saved = new WidgetWindowPlacement(1800, 990, 400, 300);
        Assert.Equal(new Rectangle(1520, 740, 400, 300),
            WidgetWindowPlacement.Resolve(saved, new[] { Primary }, Default));
        var tiny = new Rectangle(0,0,240,180);
        Assert.Equal(tiny, WidgetWindowPlacement.Resolve(new(0,0,1000,800), new[] { tiny }, Default));
    }

    [Fact]
    public void CorruptGeometryAndUnknownKindsAreIgnored()
    {
        var clean = WidgetWindowPlacement.CleanAll(new Dictionary<string, WidgetWindowPlacement>
        {
            ["NEWS"] = new(0,0,420,400), ["weather"] = new(int.MaxValue,0,420,400),
            ["markets"] = new(0,0,-1,400), ["unknown"] = new(0,0,420,400)
        });
        Assert.Equal("news", Assert.Single(clean).Key);
        Assert.Equal(new Rectangle(750,320,420,400), WidgetWindowPlacement.Resolve(new(int.MinValue,0,420,400),
            new[] { Primary }, Default));
    }

    [Fact]
    public void LocalGeometrySurvivesSettingsRoundtripButNotPortableExport()
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-widget-geometry-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "config.json");
            var exported = Path.Combine(dir, "portable.json");
            var config = new AppConfig();
            config.StandaloneWidgetPlacements["news"] = new(-1100,80,500,300);
            config.Save(path);
            var reloaded = AppConfig.ReadForImport(path);
            Assert.Equal(config.StandaloneWidgetPlacements["news"], reloaded.StandaloneWidgetPlacements["news"]);
            reloaded.WritePortableSettings(exported);
            using var doc = JsonDocument.Parse(File.ReadAllText(exported));
            Assert.False(doc.RootElement.TryGetProperty(nameof(AppConfig.StandaloneWidgetPlacements), out _));
            Assert.Empty(AppConfig.ReadForImport(exported).StandaloneWidgetPlacements);
        }
        finally { Directory.Delete(dir,true); }
    }
}
