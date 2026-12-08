using System.Security.Cryptography;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public class InstallerIntroTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !dir.GetFiles("*.sln").Any()) dir = dir.Parent;
        return dir!.FullName;
    }

    [Fact]
    public void TheIntroVideoIsTheCrawlerEdition()
    {
        var folder = Path.Combine(Root(), "src", "OpsisNewsCrawler.App", "assets", "intro");
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(folder, "intro.webm"))));
        Assert.Equal("27C62EC4CCAB1B16FED3E3C045E602C5C3FCAAA5CF730B4B689D12F085128ABE", hash);
        foreach (var name in new[] { "index.html", "intro.js", "intro.css", "poster-clean.webp" })
            Assert.True(File.Exists(Path.Combine(folder, name)), name);
        Assert.DoesNotContain("caption", File.ReadAllText(Path.Combine(folder, "index.html")));   // captions are baked into this video
    }

    [Fact]
    public void TheSetupAutomaticallyPlaysTheIntroAfterInteractiveStandaloneInstallation()
    {
        var iss = File.ReadAllText(Path.Combine(Root(), "OpsisNewsCrawler.iss"), System.Text.Encoding.UTF8);
        var line = Assert.Single(iss.Split('\n'), l => l.Contains("--installer-intro"));
        Assert.Contains("waituntilterminated skipifsilent runasoriginaluser", line);
        Assert.Contains("Check: IsSeparate", line);
        Assert.DoesNotContain("postinstall", line);
        Assert.DoesNotContain("Description:", line);
        var launch = Assert.Single(iss.Split('\n'), l => l.Contains("{cm:LaunchApp}") && l.Contains("postinstall"));
        Assert.True(iss.IndexOf(line, StringComparison.Ordinal) < iss.IndexOf(launch, StringComparison.Ordinal));
    }
}
