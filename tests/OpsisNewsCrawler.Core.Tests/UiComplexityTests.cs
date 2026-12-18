using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public class UiComplexityTests
{
    [Theory]
    [InlineData("simple", 0)]
    [InlineData(" ADVANCED ", 1)]
    [InlineData("expert", 2)]
    [InlineData(null, 2)]
    [InlineData("unknown", 2)]
    public void NormalizesWithoutHidingExistingSettingsByDefault(string? text, int expected)
    {
        Assert.Equal(expected, UiComplexity.Parse(text));
        Assert.Equal(expected, UiComplexity.Parse(UiComplexity.ToText(expected)));
        Assert.Equal("expert", new AppConfig().UiComplexityMode);
    }
}
