using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

public sealed partial class QuoteStore
{
    // Only instruments with no configured consumer and no observation/backfill for 400 calendar days.
    public const int InactiveHistoryDays = 400;
    private const int MaxArchiveBatch = 16;
    private readonly Dictionary<string, int> coldCounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> restoredCold = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string>? coldCodes;
    private string ColdDirectory => path + ".archive";

    private sealed record ColdHistory(string Code, Dictionary<string, decimal> Closes,
        Dictionary<string, Candle> Candles, string? Backfill);

    private string? ColdPath(string code)
    {
        var bytes = Encoding.UTF8.GetBytes(code.ToUpperInvariant());
        // Long or unusual keys stay in the original active store; never truncate a name.
        if (bytes.Length is 0 or > 80) return null;
        return Path.Combine(ColdDirectory, Convert.ToHexString(bytes) + ".json");
    }

    private HashSet<string> ColdCodes()
    {
        if (coldCodes is not null) return coldCodes;
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (Directory.Exists(ColdDirectory))
                foreach (var file in Directory.EnumerateFiles(ColdDirectory, "*.json"))
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    if (name.Length is 0 or > 160 || name.Length % 2 != 0) continue;
                    try { found.Add(Encoding.UTF8.GetString(Convert.FromHexString(name))); }
                    catch (FormatException) { }
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return coldCodes = found;
    }

    private ColdHistory? ReadColdStrict(string code)
    {
        var file = ColdPath(code);
        if (file is null || !File.Exists(file)) return null;
        var value = BoundedLocalFile.ReadJson<ColdHistory>(file, MaxHistoryBytes);
        if (value is null || !string.Equals(value.Code, code, StringComparison.OrdinalIgnoreCase) ||
            value.Closes is null || value.Candles is null ||
            value.Candles.Any(p => !string.Equals(p.Key, p.Value.Day, StringComparison.Ordinal)))
            throw new JsonException("invalid archived quote history");
        return value;
    }

    private ColdHistory? ReadCold(string code)
    {
        try { return ReadColdStrict(code); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        { return null; } // Never replace an unreadable archive.
    }

    private static SortedDictionary<string, T>? Recent<T>(Dictionary<string, T>? source,
        SortedDictionary<string, T>? active, int max)
    {
        if (source is null) return active;
        var merged = new SortedDictionary<string, T>(source, StringComparer.Ordinal);
        if (active is not null)
            foreach (var (day, value) in active) merged[day] = value;
        while (merged.Count > max) merged.Remove(merged.Keys.First());
        return merged.Count == 0 ? null : merged;
    }

    private (SortedDictionary<string, decimal>? Closes, SortedDictionary<string, Candle>? Candles) ReadSeries(string code)
    {
        days.TryGetValue(code, out var closes);
        candles.TryGetValue(code, out var cs);
        if (restoredCold.Contains(code) || !ColdCodes().Contains(code)) return (closes, cs);
        var cold = ReadCold(code);
        if (cold is null) return (closes, cs);
        var recentCloses = Recent(cold.Closes, closes, 130);
        var recentCandles = Recent(cold.Candles, cs, 400);
        if (closes is null && cs is null)
            coldCounts[code] = (recentCandles?.Count ?? 0) +
                (recentCloses?.Keys.Count(day => recentCandles is null || !recentCandles.ContainsKey(day)) ?? 0);
        return (recentCloses, recentCandles);
    }

    private void RestoreColdForWrite(string code)
    {
        if (!restoredCold.Add(code)) return;
        if (!ColdCodes().Contains(code)) return;
        var cold = ReadCold(code);
        if (cold is null) { restoredCold.Remove(code); return; }
        var closes = Recent(cold.Closes, days.GetValueOrDefault(code), 130);
        var cs = Recent(cold.Candles, candles.GetValueOrDefault(code), 400);
        if (closes is not null) { days[code] = closes; daysDirty = true; }
        if (cs is not null) { candles[code] = cs; candlesDirty = true; }
        if (!string.IsNullOrEmpty(cold.Backfill) && !backfill.ContainsKey(code))
        { backfill[code] = cold.Backfill; backfillDirty = true; }
        coldCounts.Remove(code);
        // Keep the durable cold copy even after restoring; a crash between active file commits cannot lose history.
    }

    private static bool OlderThan(string day, DateOnly cutoff) =>
        DateOnly.TryParseExact(day, new[] { "yyyyMMdd", "yyyy-MM-dd" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && date < cutoff;

    /// <summary>Move only inactive cache entries to individually recoverable cold snapshots.
    /// The archive is committed and read back before active removal. Existing snapshots are merged, never discarded.
    /// A failed active save leaves redundant copies, not lost history. No scheduler or network access.</summary>
    public int ArchiveInactive(IEnumerable<string> protectedCodes, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(protectedCodes);
        lock (gate)
        {
            if (daysBlocked || candlesBlocked || backfillBlocked) return 0;
            var keep = protectedCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var cutoff = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-InactiveHistoryDays);
            var count = 0;
            foreach (var code in days.Keys.Concat(candles.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToArray())
            {
                if (count >= MaxArchiveBatch) break;
                if (keep.Contains(code)) continue;
                days.TryGetValue(code, out var closes);
                candles.TryGetValue(code, out var cs);
                var marker = backfill.GetValueOrDefault(code);
                if (!(closes?.Keys.All(day => OlderThan(day, cutoff)) ?? true) ||
                    !(cs?.Keys.All(day => OlderThan(day, cutoff)) ?? true) ||
                    (marker is not null && !OlderThan(marker, cutoff))) continue;
                var file = ColdPath(code);
                if (file is null) continue;
                try
                {
                    var previous = ReadColdStrict(code);
                    var savedCloses = previous?.Closes ?? new Dictionary<string, decimal>(StringComparer.Ordinal);
                    var savedCandles = previous?.Candles ?? new Dictionary<string, Candle>(StringComparer.Ordinal);
                    if (closes is not null) foreach (var (day, value) in closes) savedCloses[day] = value;
                    if (cs is not null) foreach (var (day, value) in cs) savedCandles[day] = value;
                    var snapshot = new ColdHistory(code, savedCloses, savedCandles, marker ?? previous?.Backfill);
                    var json = JsonSerializer.Serialize(snapshot);
                    if (Encoding.UTF8.GetByteCount(json) > MaxHistoryBytes) continue;
                    Directory.CreateDirectory(ColdDirectory);
                    SafeFile.WriteAllTextIfChanged(file, json);
                    if (!string.Equals(BoundedLocalFile.ReadText(file, MaxHistoryBytes), json, StringComparison.Ordinal)) continue;
                    ColdCodes().Add(code);
                    if (days.Remove(code)) daysDirty = true;
                    if (candles.Remove(code)) candlesDirty = true;
                    if (backfill.Remove(code)) backfillDirty = true;
                    restoredCold.Remove(code);
                    coldCounts.Remove(code);
                    count++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
                {
                    // Preserve active data if the archival copy cannot be written or validated.
                }
            }
            if (count > 0) SaveCore(now, true);
            return count;
        }
    }
}
