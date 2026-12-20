namespace OpsisNewsCrawler.Core;

/// <summary>Reuse the existing explicit data-folder override used by QuoteStore and CI.
/// The default production locations are unchanged; with the override set, nothing the program keeps goes to the user's profile
/// (tests set it). Every data path must start here: a test fails the build for a direct use of the AppData folders.</summary>
public static class CrawlerDataPaths
{
    public static string Root => Resolve(Environment.GetEnvironmentVariable("OPSISNEWSCRAWLER_DATA"));
    /// <summary>The per-machine data of this user (%LocalAppData%): update files, WebView2 profile.</summary>
    public static string LocalRoot => ResolveLocal(Environment.GetEnvironmentVariable("OPSISNEWSCRAWLER_DATA"));
    public static bool IsRedirected => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPSISNEWSCRAWLER_DATA"));
    internal static string ResolveLocal(string? configured) => string.IsNullOrWhiteSpace(configured)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpsisNewsCrawler")
        : Path.Combine(configured, "local");
    internal static string Resolve(string? configured) => string.IsNullOrWhiteSpace(configured)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpsisNewsCrawler")
        : configured;
}
