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
    public void RecoveredR7RequiresBothExactSourceFiles()
    {
        var root=Root();
        var folder=Path.Combine(root,"src","OpsisNewsCrawler.App","assets","intro");
        var video=Path.Combine(folder,"intro-r7.mp4");
        var poster=Path.Combine(folder,"poster-r7.png");
        Assert.Equal(File.Exists(video),File.Exists(poster));
        if(File.Exists(video))
        {
            Assert.Equal("C005B024A5DD52FBC89A6676790E9F5FB910A6DFDE9FE838CF709634A57B458E",Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(video))));
            Assert.Equal("D1CAFCCA5F33D03C860A753933E1221E4DABF6C44B1E6ECF8A02E06A33F175B3",Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(poster))));
        }
        var project=File.ReadAllText(Path.Combine(root,"src","OpsisNewsCrawler.App","OpsisNewsCrawler.App.csproj"));
        Assert.Contains("RequireR7Intro",project);
        Assert.Contains("C005B024A5DD52FBC89A6676790E9F5FB910A6DFDE9FE838CF709634A57B458E",project);
        Assert.Contains("D1CAFCCA5F33D03C860A753933E1221E4DABF6C44B1E6ECF8A02E06A33F175B3",project);
    }

    [Fact]
    public void TheSetupOffersTheIntroOnlyAsAnOptionalLastPageStep()
    {
        var iss = File.ReadAllText(Path.Combine(Root(), "OpsisNewsCrawler.iss"), System.Text.Encoding.UTF8);
        var line = Assert.Single(iss.Split('\n'), l => l.Contains("--installer-intro"));
        Assert.Contains("postinstall skipifsilent runasoriginaluser", line);
        Assert.Contains("Check: IsSeparate", line);
        Assert.Equal(14, iss.Split('\n').Count(l => l.Contains(".PlayIntro=")));
    }
}
