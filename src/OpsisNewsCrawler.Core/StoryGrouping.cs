using System.Security.Cryptography;
using System.Text;

namespace OpsisNewsCrawler.Core;

/// <summary>Local editorial overrides. Only opaque report hashes and group IDs are persisted.
/// Neither article text nor a claim of independent verification is stored here.</summary>
public static class StoryGrouping
{
    public const int MaxReports = 4000;

    // Same exact identity used by the story dossier and the existing archive.
    // URI normalization preserves case-sensitive paths and query values.
    internal static string? CanonicalReportUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
        string.IsNullOrEmpty(uri.UserInfo)
            ? uri.GetComponents(UriComponents.HttpRequestUrl, UriFormat.UriEscaped)
            : null;

    public static string ReportId(NewsItem item)
    {
        var url = CanonicalReportUrl(item.Url);
        var identity = url is not null ? "url:" + url
            : "report:" + (item.Source ?? "") + "\n" + (item.Title ?? "") + "\n" + item.PublishedAt.UtcTicks;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    public static Dictionary<string, string> Normalize(IEnumerable<KeyValuePair<string, string>>? assignments)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in assignments ?? Enumerable.Empty<KeyValuePair<string, string>>())
        {
            if (key is null || key.Length != 64 || !key.All(Uri.IsHexDigit) ||
                !Guid.TryParseExact(value, "N", out var id)) continue;
            if (result.Count >= MaxReports) break;
            result.TryAdd(key.ToUpperInvariant(), id.ToString("N"));
        }
        return result;
    }

    public static bool TryMerge(IReadOnlyDictionary<string, string> current,
        IReadOnlyList<StoryCluster> groups, out Dictionary<string, string> updated)
    {
        updated = Normalize(current);
        if (groups.Count < 2) return false;
        var ids = groups.SelectMany(g => g.Reports).Select(ReportId).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length < 2) return false;
        var oldGroups = groups.Select(g => g.ManualGroupId).Where(x => x is not null).ToHashSet(StringComparer.Ordinal);
        var target = Guid.NewGuid().ToString("N");
        foreach (var key in updated.Where(x => oldGroups.Contains(x.Value)).Select(x => x.Key).ToArray())
            updated[key] = target;
        foreach (var id in ids) updated[id] = target;
        if (updated.Count <= MaxReports) return true;
        updated = Normalize(current);
        return false;
    }

    public static bool CanSplit(StoryCluster group, IEnumerable<NewsItem> selected)
        => IsProperSubset(group.Reports.Select(ReportId).ToHashSet(StringComparer.Ordinal),
            selected.Select(ReportId).ToHashSet(StringComparer.Ordinal));

    private static bool IsProperSubset(HashSet<string> all, HashSet<string> chosen)
        => chosen.Count > 0 && chosen.IsProperSubsetOf(all);

    public static bool TrySplit(IReadOnlyDictionary<string, string> current, StoryCluster group,
        IEnumerable<NewsItem> selected, out Dictionary<string, string> updated)
    {
        updated = Normalize(current);
        var all = group.Reports.Select(ReportId).ToHashSet(StringComparer.Ordinal);
        var chosen = selected.Select(ReportId).ToHashSet(StringComparer.Ordinal);
        if (!IsProperSubset(all, chosen)) return false;
        var remainingGroup = group.ManualGroupId ?? Guid.NewGuid().ToString("N");
        var newGroup = Guid.NewGuid().ToString("N");
        foreach (var id in all) updated[id] = chosen.Contains(id) ? newGroup : remainingGroup;
        if (updated.Count <= MaxReports) return true;
        updated = Normalize(current);
        return false;
    }

    public static Dictionary<string, string> Reset(IReadOnlyDictionary<string, string> current,
        IEnumerable<StoryCluster> groups)
    {
        var ids = groups.Select(g => g.ManualGroupId).Where(id => id is not null).ToHashSet(StringComparer.Ordinal);
        var updated = Normalize(current);
        foreach (var key in updated.Where(x => ids.Contains(x.Value)).Select(x => x.Key).ToArray())
            updated.Remove(key);
        return updated;
    }
}
