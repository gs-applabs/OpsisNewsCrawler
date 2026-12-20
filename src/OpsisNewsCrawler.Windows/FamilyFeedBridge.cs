using System.Text.Json;
using System.Globalization;
using OpsisNewsCrawler.Plugin.Abstractions;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// The "On this day" flow of Chronikologio for the bars WITHOUT Opsis. Inside Opsis both programs are plugins of one process and the flow
/// travels through <see cref="PluginFeeds"/>. When they run as separate programs (or only one of them is a plugin) Chronikologio leaves its
/// lines of the next days in a small JSON file in the per-user family folder and this bridge turns today's lines into the same feed.
/// An in-process feed with the same key always wins; the file is only read (never written), bounded, and plain text.
/// </summary>
public static class FamilyFeedBridge
{
    public const string FeedKey = "san-simera";
    public const string FileName = "san-simera.json";
    private const long MaxFileBytes = 256 * 1024;
    private const int MaxLines = 200, MaxLineLength = 300;

    private static readonly object Gate = new();
    private static PluginFeed? ours;
    private static string lastSignature = "";
    private static string lastStamp = "";
    private static bool lastHadData;
    private static DateOnly? lastDay;
    private static string? lastPath;

    private static string Stamp(string path, DateOnly day)
    {
        try { var i = new FileInfo(path); return i.Exists ? $"{path}|{i.Length}|{i.LastWriteTimeUtc.Ticks}|{day:O}" : $"{path}|missing|{day:O}"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"{path}|error|{day:O}"; }
    }

    /// <summary>The family feeds folder: <c>%LocalAppData%\Opsis\feeds</c>, or the folder named by OPSIS_FEEDS_DIR (tests).</summary>
    public static string DefaultFolder =>
        Environment.GetEnvironmentVariable("OPSIS_FEEDS_DIR") is { Length: > 0 } dir
            ? dir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Opsis", "feeds");

    /// <summary>
    /// Looks at the file and registers, refreshes or removes the bridged feed. Cheap when nothing changed (one small file read); call it
    /// from an existing timer. Returns true when the feed registry was changed.
    /// </summary>
    public static bool Sync(DateOnly? today = null, string? folder = null)
    {
        lock (Gate)
        {
            // A rich-only publisher also owns this key. Unregister removes both feed kinds.
            if (PluginFeeds.FindRich(FeedKey) is not null) return false;
            var current = PluginFeeds.Find(FeedKey);
            if (current is not null && !ReferenceEquals(current, ours))
            {
                ours = null; lastSignature = ""; lastStamp = ""; lastHadData = false; lastDay = null; lastPath = null;   // a plugin in this process provides the flow: leave it alone
                return false;
            }
            // The registry may have been cleared independently of this bridge.
            if (current is null && ours is not null)
            {
                ours = null; lastSignature = ""; lastStamp = ""; lastHadData = false; lastDay = null; lastPath = null;
            }
            var day = today ?? DateOnly.FromDateTime(DateTime.Now);
            var path = Path.GetFullPath(Path.Combine(folder ?? DefaultFolder, FileName));
            // Unchanged file on the same day and nothing to change in the registry: no read at all.
            var stamp = Stamp(path, day);
            if (stamp == lastStamp && (ours is not null) == lastHadData) return false;
            Parsed? data;
            try { data = Read(path, day); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A writer may be atomically replacing the file or a scanner may briefly lock it.
                // Retry on the existing timer, but never display yesterday's cached lines.
                lastStamp = "";
                if (ours is null || (lastDay == day && string.Equals(lastPath, path, StringComparison.OrdinalIgnoreCase))) return false;
                if (PluginFeeds.FindRich(FeedKey) is null && ReferenceEquals(PluginFeeds.Find(FeedKey), ours))
                    PluginFeeds.Unregister(FeedKey);
                ours = null; lastSignature = ""; lastHadData = false;
                return true;
            }
            lastDay = day;
            lastPath = path;
            lastStamp = stamp; lastHadData = data is not null;
            if (data is null)
            {
                if (ours is null) return false;
                PluginFeeds.Unregister(FeedKey);
                ours = null; lastSignature = "";
                return true;
            }
            var signature = JsonSerializer.Serialize(new { Day = day, data.TitleEl, data.TitleEn, data.Lines });
            if (ours is not null && signature == lastSignature) return false;
            var lines = data.Lines;
            var feed = new PluginFeed(FeedKey, data.TitleEl, data.TitleEn, () => lines.Select(l => new PluginFeedItem(l)).ToList());
            ours = feed; lastSignature = signature;
            PluginFeeds.Register(feed);
            return true;
        }
    }

    /// <summary>Forgets what this bridge registered (tests, shutdown); it does not touch a feed of a plugin.</summary>
    public static void Reset()
    {
        lock (Gate)
        {
            if (ours is not null && PluginFeeds.FindRich(FeedKey) is null && ReferenceEquals(PluginFeeds.Find(FeedKey), ours)) PluginFeeds.Unregister(FeedKey);
            ours = null; lastSignature = ""; lastStamp = ""; lastHadData = false; lastDay = null; lastPath = null;
        }
    }

    private sealed record Parsed(string TitleEl, string TitleEn, IReadOnlyList<string> Lines);

    private static Parsed? Read(string path, DateOnly day)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is 0 or > MaxFileBytes) return null;
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return null;   // no links
            var bytes = OpsisNewsCrawler.Core.BoundedLocalFile.Read(path, (int)MaxFileBytes);
            if (bytes is null) return null;
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
            var root = doc.RootElement;
            if (!UniqueFields(root) || !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var schemaVersion) || schemaVersion != 1) return null;
            if (!root.TryGetProperty("key", out var key) || key.ValueKind != JsonValueKind.String || key.GetString() != FeedKey) return null;
            if (!root.TryGetProperty("days", out var days) || days.ValueKind != JsonValueKind.Array || days.GetArrayLength() > 31) return null;
            var wanted = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var dates = new HashSet<string>(StringComparer.Ordinal);
            JsonElement? selected = null;
            foreach (var d in days.EnumerateArray())
            {
                if (!UniqueFields(d) || !d.TryGetProperty("date", out var date) || date.ValueKind != JsonValueKind.String ||
                    !DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
                    !dates.Add(date.GetString()!)) return null;
                if (date.GetString() == wanted) selected = d;
            }
            if (selected is { } today)
            {
                if (!today.TryGetProperty("lines", out var linesElement) || linesElement.ValueKind != JsonValueKind.Array) return null;
                var lines = new List<string>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var l in linesElement.EnumerateArray().Take(MaxLines))
                {
                    if (l.ValueKind != JsonValueKind.String) continue;
                    var text = Clean(l.GetString());
                    if (text.Length > 0 && seen.Add(text)) lines.Add(text);
                }
                if (lines.Count == 0) return null;
                return new Parsed(Title(root, "titleEl", "Σαν σήμερα"), Title(root, "titleEn", "On this day"), lines);
            }
            return null;   // no entry for today: the file is old, nothing is shown
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static bool UniqueFields(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return false;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return value.EnumerateObject().All(p => names.Add(p.Name));
    }

    private static string Title(JsonElement root, string name, string fallback) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && Clean(v.GetString()) is { Length: > 0 } t ? SafePrefix(t, 60) : fallback;

    // Do not split supplementary Unicode characters when fitting ticker/title limits.
    private static string SafePrefix(string text, int limit)
    {
        if (text.Length <= limit) return text;
        var end = limit;
        if (end > 0 && char.IsHighSurrogate(text[end - 1])) end--;
        return text[..end];
    }

    private static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var chars = text.Select(c => char.IsControl(c) ? ' ' : c).ToArray();
        var clean = string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return clean.Length > MaxLineLength ? SafePrefix(clean, MaxLineLength).TrimEnd() + "…" : clean;
    }
}
