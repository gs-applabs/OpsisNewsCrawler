using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>An article the user kept with Ctrl+click on the bar.</summary>
public sealed record SavedArticle(string Title, string Url, string Source, DateTimeOffset SavedAt);

/// <summary>The "read later" list: kept in %AppData%\OpsisNewsCrawler\read-later.json, newest first, at most 300 articles.</summary>
public sealed class ReadLaterStore
{
    private const int MaxItems = 300;

    // Share the report URL identity with grouping and the archive: host
    // case and fragments are immaterial, but paths and queries are not.
    public static string ArticleKey(string? url) => StoryGrouping.CanonicalReportUrl(url) ?? (url??"");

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

    public void ExportBackup(string destination) => ExportBackup(destination, Items);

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
        lock (mutationGate) return MergeBackupCore(rows);
    }

    private ImportResult MergeBackupCore(IReadOnlyList<SavedArticle> rows)
    {
        ValidateBackup(rows);
        var next = items.ToList();
        var seen = items.Select(a => ArticleKey(a.Url)).ToHashSet(StringComparer.Ordinal);
        int added = 0, duplicates = 0, skipped = 0;
        foreach (var row in rows.OrderByDescending(a => a.SavedAt))
        {
            if (!seen.Add(ArticleKey(row.Url))) { duplicates++; continue; }
            if (next.Count >= MaxItems) { skipped++; continue; }
            next.Add(row); added++;
        }
        if (added == 0) return new(added, duplicates, skipped);
        next = next.OrderByDescending(a => a.SavedAt).ToList();
        if (!TryCommit(next)) throw new IOException("Saved articles could not be merged; the existing disk list was preserved.");
        return new(added, duplicates, skipped);
    }

    private readonly string path;
    private bool saveBlocked;
    private readonly object mutationGate = new();
    private string? loadedHash;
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

    public IReadOnlyList<SavedArticle> Items { get { lock (mutationGate) return items.ToArray(); } }

    public bool Contains(string? url) { lock (mutationGate) return !string.IsNullOrEmpty(url) && items.Any(i => string.Equals(ArticleKey(i.Url), ArticleKey(url), StringComparison.Ordinal)); }

    /// <summary>False when the article (same address) is already in the list.</summary>
    public enum AddResult { Added, Duplicate, Invalid, WriteFailed }

    public bool Add(NewsItem item) => AddDetailed(item) == AddResult.Added;

    public AddResult AddDetailed(NewsItem item)
    {
        lock (mutationGate) return AddDetailedCore(item);
    }

    private AddResult AddDetailedCore(NewsItem item)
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
        lock (mutationGate) return TryRemoveCore(urls);
    }

    private bool TryRemoveCore(IEnumerable<string> urls)
    {
        var set = urls.Select(ArticleKey).ToHashSet(StringComparer.Ordinal);
        var next = items.Where(i => !set.Contains(ArticleKey(i.Url))).ToList();
        return next.Count == items.Count || TryCommit(next);
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(path)) return;
            using var lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try
            {
                var bytes = BoundedLocalFile.Read(path, BackupLimitBytes)
                    ?? throw new IOException("Saved-article file exceeds its byte limit.");
                loadedHash = Digest(bytes);
                using var reader = new StreamReader(new MemoryStream(bytes, writable: false),
                    System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                items = JsonSerializer.Deserialize<List<SavedArticle>>(reader.ReadToEnd()) ?? new();
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                saveBlocked = !SafeFile.TryKeepAsBad(path);
                if (!saveBlocked) loadedHash = null;
                items = new();
                return;
            }
            items = items.Where(i => i is not null && !string.IsNullOrWhiteSpace(i.Url))
                .Select(i => i with { Title = i.Title ?? "", Source = i.Source ?? "" })
                .GroupBy(i => ArticleKey(i.Url), StringComparer.Ordinal).Select(g => g.OrderByDescending(i => i.SavedAt).First())
                .OrderByDescending(i => i.SavedAt).Take(MaxItems).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // No recovery rename outside the cross-process lease.
            saveBlocked = true;
            items = new();
        }
    }

    /// <summary>Explicitly refresh a stale session without rewriting or repairing the live file.</summary>
    public bool TryReload()
    {
        bool changed;
        lock (mutationGate)
        {
            try
            {
                if (!File.Exists(path)) return loadedHash is null && !saveBlocked;
                using var lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                var bytes = BoundedLocalFile.Read(path, BackupLimitBytes);
                if (bytes is null) return false;
                using var reader = new StreamReader(new MemoryStream(bytes, writable: false),
                    System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                var rows = JsonSerializer.Deserialize<List<SavedArticle>>(reader.ReadToEnd());
                if (rows is null) return false;
                ValidateBackup(rows);
                var next = rows.GroupBy(a => ArticleKey(a.Url), StringComparer.Ordinal)
                    .Select(g => g.OrderByDescending(a => a.SavedAt).First())
                    .OrderByDescending(a => a.SavedAt).ToList();
                changed = !items.SequenceEqual(next);
                items = next;
                loadedHash = Digest(bytes);
                saveBlocked = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
            { return false; }
        }
        if (changed) Changed?.Invoke();
        return true;
    }

    private static string Digest(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));

    private bool TryCommit(List<SavedArticle> next)
    {
        if (saveBlocked) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            using var lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            string? actual = null;
            try
            {
                var bytes = BoundedLocalFile.Read(path, BackupLimitBytes);
                if (bytes is null) return false;
                actual = Digest(bytes);
            }
            catch (FileNotFoundException) { }
            if (!string.Equals(actual, loadedHash, StringComparison.Ordinal)) return false;
            var json = JsonSerializer.Serialize(next);
            var payload = System.Text.Encoding.UTF8.GetBytes(json);
            if (payload.Length > BackupLimitBytes) return false;
            SafeFile.WriteAllText(path, json);
            loadedHash = Digest(payload);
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
