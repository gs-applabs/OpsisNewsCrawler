using System.Drawing;
using OpsisNewsCrawler.Windows;
using Xunit;

namespace OpsisNewsCrawler.Plugin.Tests;

public sealed class P1GalleryContrastTests
{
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
