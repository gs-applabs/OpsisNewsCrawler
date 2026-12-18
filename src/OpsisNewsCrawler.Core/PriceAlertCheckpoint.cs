using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>Separate bounded runtime checkpoint. Never rewrites user settings.
/// Only an exact, unique enabled rule can inherit a saved latch.</summary>
public static class PriceAlertCheckpoint
{
    private const int MaxBytes = 256 * 1024;
    private const int MaxRules = 200;
    public sealed record Entry(string Key, bool Fired, DateTimeOffset At, decimal Value);
    public sealed record Snapshot(int Schema, Entry[] Entries);

    private static string Key(PriceAlert a)
    {
        string Number(decimal n) => n.ToString("G29", CultureInfo.InvariantCulture);
        var identity = JsonSerializer.Serialize(new {
            source = (int)a.Source, code = a.Code.ToUpperInvariant(), market = (a.Market ?? "").ToUpperInvariant(),
            a.Above, a.Metric, threshold = Number(a.Threshold), margin = Number(a.RearmMargin), a.MaxAgeMinutes
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    private static IEnumerable<(string Key, PriceAlert Alert)> Unique(IEnumerable<PriceAlert> rules) =>
        rules.Take(MaxRules).Where(a => a.Enabled && !string.IsNullOrWhiteSpace(a.Code) && a.Metric is "price" or "changePercent")
            .GroupBy(Key, StringComparer.Ordinal).Where(g => g.Count() == 1)
            .Select(g => (g.Key, g.Single()));

    public static void Restore(string path, IEnumerable<PriceAlert> rules, DateTimeOffset now)
    {
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (input.Length is <= 0 or > MaxBytes) return;
            var bytes = new byte[(int)input.Length];
            input.ReadExactly(bytes);
            if (input.ReadByte() != -1) return;
            var snapshot = JsonSerializer.Deserialize<Snapshot>(bytes);
            if (snapshot?.Schema != 1 || snapshot.Entries == null || snapshot.Entries.Length > MaxRules) return;
            var valid = snapshot.Entries.Where(e => e != null && e.Key != null && e.Key.Length == 64 &&
                e.At > DateTimeOffset.MinValue && e.At <= now.AddMinutes(5))
                .GroupBy(e => e.Key, StringComparer.Ordinal).Where(g => g.Count() == 1)
                .ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);
            foreach (var (key, a) in Unique(rules))
            {
                if (!valid.TryGetValue(key, out var saved) ||
                    (a.Metric == "price" && saved.Value <= 0)) continue;
                a.Fired = saved.Fired;
                a.LastObservationAt = saved.At;
                a.LastObservationValue = saved.Value;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { /* A missing/corrupt checkpoint never prevents live alert evaluation. */ }
    }

    public static void Save(string path, IEnumerable<PriceAlert> rules)
    {
        try
        {
            // A newer or unreadable checkpoint is not ours to overwrite. Live
            // evaluation stays available; keep its bytes for recovery/downgrade.
            if (File.Exists(path))
            {
                var previous = BoundedLocalFile.ReadJson<Snapshot>(path, MaxBytes);
                if (previous?.Schema != 1 || previous.Entries == null || previous.Entries.Length > MaxRules) return;
            }
            var entries = Unique(rules).Where(x => x.Alert.LastObservationAt.HasValue && x.Alert.LastObservationValue.HasValue)
                .Select(x => new Entry(x.Key, x.Alert.Fired, x.Alert.LastObservationAt!.Value, x.Alert.LastObservationValue!.Value))
                .OrderBy(x => x.Key, StringComparer.Ordinal).ToArray();
            var text = JsonSerializer.Serialize(new Snapshot(1, entries));
            if (Encoding.UTF8.GetByteCount(text) > MaxBytes) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            SafeFile.WriteAllTextIfChanged(path, text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException or NotSupportedException)
        { /* Keep live alerts usable even if checkpoint persistence is unavailable. */ }
    }
}
