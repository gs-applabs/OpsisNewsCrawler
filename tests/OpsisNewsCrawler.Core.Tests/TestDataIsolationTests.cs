using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public class TestDataIsolationTests
{
    [Fact]
    public void DefaultDataPathsStayOutOfTheUserProfile()
    {
        var paths = new[]
        {
            CrawlerDataPaths.Root, CrawlerDataPaths.LocalRoot, Log.Path, AppConfig.DefaultPath, DataCache.Folder,
            BreakingFeedback.DefaultPath, NewsArchive.DefaultPath, QuoteStore.DefaultPath, ReadLaterStore.DefaultPath,
            ReadStore.DefaultPath, UpdateResultLog.DefaultPath,
        };
        Assert.All(paths, p => Assert.StartsWith(TestDataIsolation.Root, p, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void OnlyCrawlerDataPathsResolvesTheAppDataFolders()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "OpsisNewsCrawler.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var separator = Path.DirectorySeparatorChar;
        var offenders = Directory.EnumerateFiles(Path.Combine(dir!.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separator}obj{separator}") && Path.GetFileName(f) != "CrawlerDataPaths.cs")
            .Where(f => File.ReadAllText(f) is var text &&
                        (text.Contains("SpecialFolder.ApplicationData), \"OpsisNewsCrawler\"") ||
                         text.Contains("SpecialFolder.LocalApplicationData), \"OpsisNewsCrawler\"")))
            .Select(Path.GetFileName);
        Assert.Empty(offenders);
    }
}
