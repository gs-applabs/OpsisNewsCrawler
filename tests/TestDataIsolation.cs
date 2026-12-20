using Xunit;
using System.Runtime.CompilerServices;

// Linked into every test project: whatever a test creates (host, plugin, log, cache, settings) stays in a temporary folder
// and never reaches the signed-in user's %AppData% / %LocalAppData%. Child processes inherit the variable.
internal static class TestDataIsolation
{
    internal static readonly string Root = Path.Combine(Path.GetTempPath(), "opsis-test-data-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N"));

    [ModuleInitializer]
    internal static void Redirect() => Environment.SetEnvironmentVariable("OPSISNEWSCRAWLER_DATA", Root);
}

// Guards the redirect in each test assembly that links this file.
public class TestDataRedirectGuard
{
    [Fact]
    public void LogAndSettingsOfThisTestRunAreTemporary()
    {
        Assert.StartsWith(TestDataIsolation.Root, OpsisNewsCrawler.Core.Log.Path, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(TestDataIsolation.Root, OpsisNewsCrawler.Core.AppConfig.DefaultPath, StringComparison.OrdinalIgnoreCase);
    }
}
