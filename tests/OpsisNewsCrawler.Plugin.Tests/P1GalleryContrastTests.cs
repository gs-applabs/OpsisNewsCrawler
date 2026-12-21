using System.Drawing;
using OpsisNewsCrawler.Windows;
using Xunit;

namespace OpsisNewsCrawler.Plugin.Tests;

public sealed class P1GalleryContrastTests
{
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
