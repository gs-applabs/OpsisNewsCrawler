namespace OpsisNewsCrawler.Core;

/// <summary>Bounded local suite-event timeline; no timers, network, or disk access.</summary>
public sealed class ActivityTimeline
{
    public const int MaxEntries = 500;
    private readonly object gate = new();
    private readonly Dictionary<string, TimelineEvent> entries = new(StringComparer.OrdinalIgnoreCase);

    private static string Identity(TimelineEvent item) => $"{item.Origin}\u001f{item.Kind}\u001f{item.Key}";

    public bool Add(TimelineEvent? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.Key) || string.IsNullOrWhiteSpace(item.Title) ||
            string.IsNullOrWhiteSpace(item.Origin) || string.IsNullOrWhiteSpace(item.Kind) ||
            item.Key.Length > 2048 || item.Title.Length > 4096 || item.Origin.Length > 256 || item.Kind.Length > 64 ||
            item.Url?.Length > 4096) return false;
        lock (gate)
        {
            var key = Identity(item);
            if (entries.TryGetValue(key, out var previous) && (previous.At > item.At || previous == item)) return false;
            entries[key] = item;
            if (entries.Count > MaxEntries)
                entries.Remove(entries.MinBy(x => x.Value.At).Key);
            return true;
        }
    }

    public void Load(IEnumerable<TimelineEvent> saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        lock (gate)
        {
            entries.Clear();
            foreach (var item in saved.Take(MaxEntries * 4)) Add(item);
        }
    }

    public IReadOnlyList<TimelineEvent> Snapshot()
    {
        lock (gate) return entries.Values.OrderByDescending(x => x.At).ToArray();
    }
}
