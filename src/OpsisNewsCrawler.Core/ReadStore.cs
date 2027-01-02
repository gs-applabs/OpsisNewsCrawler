using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>
/// Remembers which articles the user already opened (URL → time), in %AppData%\OpsisNewsCrawler\read.json.
/// Entries older than 14 days are dropped. Use from the UI thread.
/// </summary>
public sealed class ReadStore
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(14);
    /// <summary>N38: the newest links only; a heavy reader never grows the file without end.</summary>
    public const int MaxEntries = 5000;

    private readonly string path;
    private bool saveBlocked;
    private readonly Dictionary<string, DateTimeOffset> read = new(StringComparer.Ordinal);
    private DateTimeOffset nextPrune = DateTimeOffset.MinValue;

    public static string DefaultPath => Path.Combine(
        CrawlerDataPaths.Root, "read.json");

    public ReadStore(string? path = null)
    {
        this.path = path ?? DefaultPath;
        Load();
    }

    public int Count { get { PruneIfDue(DateTimeOffset.UtcNow); return read.Count; } }

    // Preserve opaque acknowledgement namespaces, but treat the actual
    // article path and query as case-sensitive. Existing persisted URL keys
    // are normalized on load; no extra acknowledgement store.
    internal static string Key(string value)
    {
        if(value.StartsWith("breaking:",StringComparison.OrdinalIgnoreCase))
        {
            var url=value["breaking:".Length..];
            return "breaking:"+(StoryGrouping.CanonicalReportUrl(url)??url.ToUpperInvariant());
        }
        return StoryGrouping.CanonicalReportUrl(value)??value.ToUpperInvariant();
    }

    public bool IsRead(string? url) => !string.IsNullOrEmpty(url) &&
        read.TryGetValue(Key(url), out var when) && when >= DateTimeOffset.UtcNow - Retention;

    public void MarkRead(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        MarkReadMany(new[] { url });
    }

    /// <summary>A single event can acknowledge many headlines. Commit the complete
    /// acknowledgement once, synchronously, with the existing retention policy.</summary>
    public void MarkReadMany(IEnumerable<string?> urls)
    {
        ArgumentNullException.ThrowIfNull(urls);
        var now = DateTimeOffset.UtcNow;
        var changed = false;
        foreach (var url in urls)
        {
            if (string.IsNullOrWhiteSpace(url)) continue;
            if (!changed) PruneIfDue(now);
            read[Key(url)] = now;
            changed = true;
            if (read.Count > MaxEntries) Trim();
        }
        if (changed) Save();
    }

    public void Clear()
    {
        read.Clear();
        Save();
    }

    /// <summary>Keeps the newest 90 % of the limit, so trimming does not happen on every click.</summary>
    private void Trim()
    {
        foreach (var key in read.OrderBy(p => p.Value).Take(read.Count - MaxEntries * 9 / 10).Select(p => p.Key).ToList()) read.Remove(key);
    }

    // No new timer: clean on existing user activity and never report expired entries as read.
    private void PruneIfDue(DateTimeOffset now)
    {
        if (now < nextPrune) return;
        nextPrune = now.AddHours(1);
        foreach (var key in read.Where(p => p.Value < now - Retention).Select(p => p.Key).ToList()) read.Remove(key);
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(path)) return;
            var data = BoundedLocalFile.ReadJson<Dictionary<string, DateTimeOffset>>(path, 16 * 1024 * 1024);
            if (data is null) return;
            var cutoff = DateTimeOffset.UtcNow - Retention;
            foreach (var (url, when) in data)
                if(!string.IsNullOrWhiteSpace(url)&&when>=cutoff)
                {
                    var key=Key(url);
                    if(!read.TryGetValue(key,out var previous)||when>previous)read[key]=when;
                }
            if (read.Count > MaxEntries) Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            saveBlocked = ex is not (JsonException or NotSupportedException) || !SafeFile.TryKeepAsBad(path);
            // A damaged file just means nothing is marked as read.
        }
    }

    private void Save()
    {
        if (saveBlocked) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            SafeFile.WriteAllText(path, JsonSerializer.Serialize(read));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
