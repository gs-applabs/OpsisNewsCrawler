using Xunit;
namespace OpsisNewsCrawler.Core.Tests;
public class TickerSpeedInputTests
{
    [Theory]
    [InlineData(60, 120, false, 60)]
    [InlineData(60, -120, false, 60)]
    [InlineData(60, 0, true, 60)]
    [InlineData(60, 120, true, 70)]
    [InlineData(60, -120, true, 50)]
    [InlineData(10, -120, true, 10)]
    [InlineData(400, 120, true, 400)]
    public void WheelRequiresPointerAndClampsWithoutInheritance(double current, int delta, bool pointerOver, double expected)
        => Assert.Equal(expected, TickerSpeedInput.WheelSpeed(current, delta, pointerOver));
    [Theory]
    [InlineData(90, 60, false, false, 90)]
    [InlineData(90, 0, false, true, 90)]
    [InlineData(0, 60, false, true, 0)]
    [InlineData(90, 70, true, false, 70)]
    [InlineData(90, 0, true, true, 0)]
    [InlineData(90, 0, true, false, 10)]
    public void OnlyExplicitSettingsEditsCanReplaceLiveSpeed(int current, int value, bool edited, bool inheritance, int expected)
        => Assert.Equal(expected, TickerSpeedInput.ResolveSetting(current, value, edited, inheritance));
}
