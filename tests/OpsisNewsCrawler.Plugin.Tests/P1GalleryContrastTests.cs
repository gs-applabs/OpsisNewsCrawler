using System.Drawing;
using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Windows;
using Xunit;

namespace OpsisNewsCrawler.Plugin.Tests;

public sealed class P1GalleryContrastTests
{
    [Theory]
    [InlineData(60,true,1.0)]
    [InlineData(80,false,.8)]
    [InlineData(10,false,.6)]
    [InlineData(110,false,1.0)]
    public void SettingsOpacityPreservesPreferenceButHonorsHighContrast(int percent,bool highContrast,double expected)
        => Assert.Equal(expected,SettingsForm.EffectiveOpacity(percent,highContrast));

    [Theory]
    [InlineData(118, 118, 118)]
    [InlineData(120, 160, 190)]
    [InlineData(190, 60, 90)]
    public void CustomTintUsesContrastBasedForeground(int r, int g, int b)
    {
        var tint = Color.FromArgb(r, g, b);
        Assert.True(GalleryColorContrast.ContrastRatio(GalleryColorContrast.Foreground(tint), tint) >= 4.5);
    }

    [Theory]
    [InlineData(9, 20, -1)]
    [InlineData(10, 20, 80)]
    [InlineData(109, 20, 99)]
    [InlineData(110, 20, -1)]
    [InlineData(50, 50, -1)]
    public void CandleHitOnlyInsideVisiblePlot(int x, int y, int expected)
        => Assert.Equal(expected, CandleChart.HitCandle(new Rectangle(10, 10, 100, 40), new Point(x, y), 100, 20));

    [Fact]
    public void LineChartDoesNotBridgeMissingObservations()
        => Assert.Equal(new[] { (0, 2), (3, 1), (6, 2) },
            LineChart.FiniteRuns(new[] { 1d, 2d, double.NaN, 4d, double.PositiveInfinity, double.NegativeInfinity, 7d, 8d }).ToArray());

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1)]
    [InlineData(101)]
    public void GaugeRejectsInvalidScores(double score) => Assert.Null(FearGreedGauge.ValidScore(score));

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public void GaugePreservesValidScores(double score) => Assert.Equal(score, FearGreedGauge.ValidScore(score));

    [Theory]
    [InlineData(0)]
    [InlineData(680)]
    [InlineData(1280)]
    public void AnalyticsColumnsFitAvailableWidth(int width)
    {
        var (name, detail) = AnalyticsForm.ColumnWidths(width);
        Assert.True(name >= 0 && detail >= 0);
        Assert.Equal(width, name + detail);
    }

    [Theory]
    [InlineData(210, 12, 17, 4, 177)]
    [InlineData(120, 12, 17, 4, 87)]
    [InlineData(0, 12, 17, 4, 1)]
    [InlineData(400, 24, 34, 8, 334)]
    public void GalleryWidthFitsTheAvailableViewport(int width, int padding, int scroll, int margin, int expected)
        => Assert.Equal(expected, GalleryColorContrast.CardWidth(width, padding, scroll, margin));

    [Theory]
    [InlineData(96, 100, 40, 20, 100)]
    [InlineData(96, 100, 180, 20, 200)]
    [InlineData(192, 160, 400, 40, 440)]
    [InlineData(192, 160, 40, 20, 320)]
    public void GalleryHeightGrowsForWrappedText(int dpi, int scale, int text, int padding, int expected)
        => Assert.Equal(expected, GalleryColorContrast.CardHeightForContent(dpi, scale, text, padding));

    [Fact]
    public void GalleryRefreshRetainsOnlyAnUnambiguousArticleAfterReordering()
    {
        var original = new NewsItem("Headline", "https://example.com/a", "Source", DateTimeOffset.UtcNow);
        var other = original with { Url = "https://example.com/b" };
        var publisher = original with { Source = "Other source" };
        var updated = original with { Summary = "Updated article context" };
        Assert.Equal(2, CrawlerWidgetPanel.FindRetainedGalleryItem(new[] { other, publisher, updated }, original));
        Assert.Equal(-1, CrawlerWidgetPanel.FindRetainedGalleryItem(new[] { other, publisher }, original));
        Assert.Equal(-1, CrawlerWidgetPanel.FindRetainedGalleryItem(new[] { original, updated }, original));
        Assert.Equal(-1, CrawlerWidgetPanel.FindRetainedGalleryItem(new[] { original }, null));
    }

    [Fact]
    public void GalleryIdentityIncludesScreenReaderTextAndDestination()
    {
        var first = new CrawlerWidgetPanel.GalleryCardIdentity("same clipped text", "https://example.com/a", "Headline", "Full summary");
        Assert.Equal(first, first with { });
        Assert.NotEqual(first, first with { Description = "Corrected full summary" });
        Assert.NotEqual(first, first with { Name = "Corrected headline" });
        Assert.NotEqual(first, first with { Url = "https://example.com/b" });
    }

    [Theory]
    [InlineData(0, 0, 0, true)]
    [InlineData(255, 255, 255, false)]
    [InlineData(0, 188, 212, false)]
    public void AccentBannerPicksLegibleForeground(int r, int g, int b, bool white)
    {
        var onAccent = GalleryColorContrast.Foreground(Color.FromArgb(r,g,b));
        Assert.Equal(white ? Color.White : Color.Black, onAccent);
        Assert.True(GalleryColorContrast.ContrastRatio(onAccent, Color.FromArgb(r, g, b)) >= 4.5,
            "Breaking headline banner must preserve WCAG AA contrast on the Opsis accent.");
    }

    [Theory]
    [InlineData(double.NaN, .82, .82)]
    [InlineData(double.PositiveInfinity, .82, .82)]
    [InlineData(double.NegativeInfinity, double.NaN, .94)]
    [InlineData(.1, .82, .3)]
    [InlineData(1.5, .82, 1.0)]
    public void TickerOpacityRemainsFinite(double requested, double previous, double expected) =>
        Assert.Equal(expected, Theme.NormalizeOpacity(requested, previous));

    [Theory]
    [InlineData(96, 100)]
    [InlineData(144, 150)]
    [InlineData(192, 200)]
    [InlineData(384, 400)]
    public void GalleryCardsScaleWithMonitorDpiWithoutCreatingAnotherWindow(int dpi, int pixels)
    {
        Assert.Equal(pixels, GalleryColorContrast.CardHeightForDpi(dpi));
    }
}
