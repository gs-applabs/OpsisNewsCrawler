using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>An article the user kept with Ctrl+click on the bar.</summary>
public sealed record SavedArticle(string Title, string Url, string Source, DateTimeOffset SavedAt);

/// <summary>The "read later" list: kept in %AppData%\OpsisNewsCrawler\read-later.json, newest first, at most 300 articles.</summary>
public sealed class ReadLaterStore
{
    private const int MaxItems = 300;

    /// <summary>Read-only projection of saved articles; no network or disk work.</summary>
    public static IReadOnlyList<SavedArticle> Query(IEnumerable<SavedArticle> source, string search, int sort,
        string? sourceFilter = null, DateTimeOffset? savedSince = null)
    {
        var words=(search??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var compare=System.Globalization.CultureInfo.CurrentCulture.CompareInfo;
        bool Match(string value,string word)=>compare.IndexOf(value??"",word,System.Globalization.CompareOptions.IgnoreCase|System.Globalization.CompareOptions.IgnoreNonSpace)>=0;
        var rows=source.Where(a=>(sourceFilter is null || string.Equals(a.Source,sourceFilter,StringComparison.OrdinalIgnoreCase)) &&
            (!savedSince.HasValue || a.SavedAt>=savedSince.Value) &&
            words.All(w=>Match(a.Title,w)||Match(a.Source,w)||Match(a.Url,w)));
        return (sort switch {
            1=>rows.OrderBy(a=>a.SavedAt),
            2=>rows.OrderBy(a=>a.Source,StringComparer.CurrentCultureIgnoreCase).ThenByDescending(a=>a.SavedAt),
            3=>rows.OrderBy(a=>a.Title,StringComparer.CurrentCultureIgnoreCase).ThenByDescending(a=>a.SavedAt),
            _=>rows.OrderByDescending(a=>a.SavedAt)
        }).ToArray();
    }

    /// <summary>Plain text, not an HTML or executable export.</summary>
    public static string CopyText(IEnumerable<SavedArticle> rows) =>
        string.Join(Environment.NewLine+Environment.NewLine,rows
            .Where(a=>Uri.TryCreate(a.Url,UriKind.Absolute,out var uri) && (uri.Scheme=="http"||uri.Scheme=="https"))
            .Select(a=>a.Title+Environment.NewLine+a.Source+Environment.NewLine+a.Url));
    // Portable backup uses the existing store and atomic writer, never a second history.
    private const int BackupLimitBytes = 16 * 1024 * 1024;
    public sealed record Backup(int Version, IReadOnlyList<SavedArticle> Articles);
    public sealed record ImportResult(int Added, int Duplicates, int CapacitySkipped);

    private static void ValidateBackup(IReadOnlyList<SavedArticle>? rows)
    {
        if (rows is null || rows.Count > MaxItems)
            throw new InvalidDataException("Invalid saved-article backup size.");
        foreach (var row in rows)
        {
            if (row is null || row.Title is null || row.Source is null || row.Url is null ||
                row.Title.Length > 8192 || row.Source.Length > 2048 || row.Url.Length > 8192 ||
                !Uri.TryCreate(row.Url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidDataException("Invalid saved article in backup.");
        }
    }

    public void ExportBackup(string destination) => ExportBackup(destination, items.ToArray());

    public void ExportBackup(string destination, IReadOnlyList<SavedArticle> rows)
    {
        if (string.Equals(Path.GetFullPath(destination), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a destination outside the live saved-article store.");
        ValidateBackup(rows);
        var json = JsonSerializer.Serialize(new Backup(1, rows));
        if (System.Text.Encoding.UTF8.GetByteCount(json) > BackupLimitBytes)
            throw new InvalidDataException("Saved-article backup exceeds its byte limit.");
        SafeFile.WriteAllText(destination, json);
    }

    /// <summary>Portable, static browser bookmark file. No script, tracking resources or automatic navigation.</summary>
    public void ExportBookmarks(string destination, IReadOnlyList<SavedArticle> rows)
    {
        if (string.Equals(Path.GetFullPath(destination), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a destination outside the live saved-article store.");
        ValidateBackup(rows);
        var html = new System.Text.StringBuilder("<!DOCTYPE NETSCAPE-Bookmark-file-1>\n<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">\n<TITLE>OPSIS NewsCrawler</TITLE>\n<H1>OPSIS NewsCrawler</H1>\n<DL><p>\n");
        foreach (var row in rows)
        {
            html.Append("    <DT><A HREF=\"").Append(System.Net.WebUtility.HtmlEncode(row.Url))
                .Append("\" ADD_DATE=\"").Append(row.SavedAt.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\">").Append(System.Net.WebUtility.HtmlEncode(row.Title)).Append("</A>\n");
        }
        html.Append("</DL><p>\n");
        var output = html.ToString();
        if (System.Text.Encoding.UTF8.GetByteCount(output) > BackupLimitBytes)
            throw new InvalidDataException("Bookmark export exceeds its byte limit.");
        SafeFile.WriteAllText(destination, output);
    }

    public static IReadOnlyList<SavedArticle> ReadBackup(string source)
    {
        var backup = BoundedLocalFile.ReadJson<Backup>(source, BackupLimitBytes);
        if (backup is null || backup.Version != 1)
            throw new InvalidDataException("Unsupported saved-article backup.");
        ValidateBackup(backup.Articles);
        return backup.Articles.ToArray();
    }

    // Merge is non-destructive: existing items always win, no existing article is
    // evicted at capacity, and memory is updated only after the disk write commits.
    public ImportResult MergeBackup(IReadOnlyList<SavedArticle> rows)
    {
        ValidateBackup(rows);
        var next = items.ToList();
        var seen = items.Select(a => a.Url).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int added = 0, duplicates = 0, skipped = 0;
        foreach (var row in rows.OrderByDescending(a => a.SavedAt))
        {
            if (!seen.Add(row.Url)) { duplicates++; continue; }
            if (next.Count >= MaxItems) { skipped++; continue; }
            next.Add(row); added++;
        }
        if (added == 0) return new(added, duplicates, skipped);
        if (saveBlocked) throw new IOException("Saved-article persistence is blocked.");
        next = next.OrderByDescending(a => a.SavedAt).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        SafeFile.WriteAllText(path, JsonSerializer.Serialize(next));
        items = next;
        Changed?.Invoke();
        return new(added, duplicates, skipped);
    }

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
    public enum AddResult { Added, Duplicate, Invalid, WriteFailed }

    public bool Add(NewsItem item) => AddDetailed(item) == AddResult.Added;

    public AddResult AddDetailed(NewsItem item)
    {
        var row = new SavedArticle(item.Title, item.Url, item.Source, DateTimeOffset.Now);
        try { ValidateBackup(new[] { row }); }
        catch (InvalidDataException) { return AddResult.Invalid; }
        if (Contains(item.Url)) return AddResult.Duplicate;
        var next = items.ToList();
        next.Insert(0, row);
        if (next.Count > MaxItems) next.RemoveRange(MaxItems, next.Count - MaxItems);
        return TryCommit(next) ? AddResult.Added : AddResult.WriteFailed;
    }

    public void Remove(IEnumerable<string> urls) => TryRemove(urls);

    // Keep the existing API; callers that display feedback can inspect persistence.
    public bool TryRemove(IEnumerable<string> urls)
    {
        var set = new HashSet<string>(urls, StringComparer.OrdinalIgnoreCase);
        var next = items.Where(i => !set.Contains(i.Url)).ToList();
        return next.Count == items.Count || TryCommit(next);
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

    private bool TryCommit(List<SavedArticle> next)
    {
        if (saveBlocked) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            SafeFile.WriteAllText(path, JsonSerializer.Serialize(next));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        items = next;
        Changed?.Invoke();
        return true;
    }
}
