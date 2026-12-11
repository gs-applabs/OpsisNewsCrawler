using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>An article the user kept with Ctrl+click on the bar.</summary>
public sealed record SavedArticle(string Title, string Url, string Source, DateTimeOffset SavedAt);

/// <summary>The "read later" list: kept in %AppData%\OpsisNewsCrawler\read-later.json, newest first, at most 300 articles.</summary>
public sealed class ReadLaterStore
{
    private const int MaxItems = 300;

    /// <summary>Read-only projection of saved articles; no network or disk work.</summary>
    public static IReadOnlyList<SavedArticle> Query(IEnumerable<SavedArticle> source, string search, int sort)
    {
        var words=(search??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var compare=System.Globalization.CultureInfo.CurrentCulture.CompareInfo;
        bool Match(string value,string word)=>compare.IndexOf(value??"",word,System.Globalization.CompareOptions.IgnoreCase|System.Globalization.CompareOptions.IgnoreNonSpace)>=0;
        var rows=source.Where(a=>words.All(w=>Match(a.Title,w)||Match(a.Source,w)||Match(a.Url,w)));
        return (sort switch {
            1=>rows.OrderBy(a=>a.SavedAt),
            2=>rows.OrderBy(a=>a.Source,StringComparer.CurrentCultureIgnoreCase).ThenByDescending(a=>a.SavedAt),
            _=>rows.OrderByDescending(a=>a.SavedAt)
        }).ToArray();
    }

    /// <summary>Plain text, not an HTML or executable export.</summary>
    public static string CopyText(IEnumerable<SavedArticle> rows) =>
        string.Join(Environment.NewLine+Environment.NewLine,rows
            .Where(a=>Uri.TryCreate(a.Url,UriKind.Absolute,out var uri) && (uri.Scheme=="http"||uri.Scheme=="https"))
            .Select(a=>a.Title+Environment.NewLine+a.Source+Environment.NewLine+a.Url));
    private readonly string path;
    private bool saveBlocked;
    private List<SavedArticle> items = new();

    public static string DefaultPath => Path.Combine(
        CrawlerDataPaths.Root, "read-later.json");

    public ReadLaterStore(string? path = null)
    {
        this.path = path ?? DefaultPath;
        Load();
    }

    /// <summary>Raised after the list changed (also when another part of the program changed it).</summary>
    public event Action? Changed;

    public IReadOnlyList<SavedArticle> Items => items;

    public bool Contains(string? url) => !string.IsNullOrEmpty(url) && items.Any(i => string.Equals(i.Url, url, StringComparison.OrdinalIgnoreCase));

    /// <summary>False when the article (same address) is already in the list.</summary>
    public bool Add(NewsItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Url) || Contains(item.Url)) return false;
        items.Insert(0, new SavedArticle(item.Title, item.Url, item.Source, DateTimeOffset.Now));
        if (items.Count > MaxItems) items.RemoveRange(MaxItems, items.Count - MaxItems);
        Save();
        Changed?.Invoke();
        return true;
    }

    public void Remove(IEnumerable<string> urls)
    {
        var set = new HashSet<string>(urls, StringComparer.OrdinalIgnoreCase);
        if (items.RemoveAll(i => set.Contains(i.Url)) == 0) return;
        Save();
        Changed?.Invoke();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(path)) return;
            items = BoundedLocalFile.ReadJson<List<SavedArticle>>(path, 16 * 1024 * 1024) ?? new();
            items = items.Where(i => i is not null && !string.IsNullOrWhiteSpace(i.Url))
                .Select(i => i with { Title = i.Title ?? "", Source = i.Source ?? "" })
                .GroupBy(i => i.Url, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderByDescending(i => i.SavedAt).First())
                .OrderByDescending(i => i.SavedAt).Take(MaxItems).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            saveBlocked = ex is not (JsonException or NotSupportedException) || !SafeFile.TryKeepAsBad(path);
            items = new();
        }
    }

    private void Save()
    {
        if (saveBlocked) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            SafeFile.WriteAllText(path, JsonSerializer.Serialize(items));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
