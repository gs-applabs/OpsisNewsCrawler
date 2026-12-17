using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public class VisualPresetPolicyTests
{
    [Fact]
    public void PresetsUseDistinctKeysAndValidExistingSettings()
    {
        Assert.Equal(3, VisualPresetPolicy.All.Count);
        Assert.Equal(3, VisualPresetPolicy.All.Select(p => p.Key).Distinct().Count());
        Assert.All(VisualPresetPolicy.All, p =>
        {
            Assert.InRange(p.Opacity, 30, 100);
            Assert.Contains(p.ThemeName, new[] { "system", "dark", "Contrast" });
            Assert.Contains(p.Backdrop, new[] { "acrylic", "blur", "gradient" });
        });
        var contrast = Assert.Single(VisualPresetPolicy.All.Where(p => p.Key == "accessible"));
        Assert.Equal(100, contrast.Opacity);
        Assert.False(contrast.EdgeFade);
    }
}
