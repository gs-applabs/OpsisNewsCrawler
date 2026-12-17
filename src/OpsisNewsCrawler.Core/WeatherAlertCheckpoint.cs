using System.Text;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>Profile-local memory of active forecast warnings, independent of price-rule latches.
/// Adapted from the parallel AlertStateStore weather logic; use on the host UI thread.</summary>
public sealed class WeatherAlertCheckpoint
{
    private const int MaxBytes = 256 * 1024, MaxEntries = 100, MaxKeyLength = 256;
    public static readonly TimeSpan Memory = TimeSpan.FromHours(12);
    private sealed record Snapshot(int Schema, Dictionary<string, DateTimeOffset> Weather);
    private readonly string path;
    private bool saveBlocked;
    private Dictionary<string, DateTimeOffset> seen = new(StringComparer.Ordinal);

    public WeatherAlertCheckpoint(string path)
    {
        this.path = path;
        try
        {
            if (!File.Exists(path)) return;
            var saved = BoundedLocalFile.ReadJson<Snapshot>(path, MaxBytes);
            if (saved?.Schema != 1 || saved.Weather is null || saved.Weather.Count > MaxEntries ||
                saved.Weather.Keys.Any(k => !ValidKey(k)))
            {
                saveBlocked = true; // preserve an unknown or invalid schema for recovery
                return;
            }
            seen = new(saved.Weather, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            saveBlocked = ex is not (JsonException or NotSupportedException) || !SafeFile.TryKeepAsBad(path);
        }
    }

    private static bool ValidKey(string? key) => !string.IsNullOrWhiteSpace(key) && key.Length <= MaxKeyLength;

    /// <summary>A successful empty forecast clears the active set. Network failures must not call this method.</summary>
    public IReadOnlyList<string> Update(IEnumerable<string> active, DateTimeOffset now)
    {
        var keys = active.Where(ValidKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(MaxEntries).ToArray();
        var fresh = keys.Where(k => !seen.TryGetValue(k, out var previous) ||
            previous > now || now - previous > Memory).ToArray();
        if (keys.Length == 0 && seen.Count == 0) return fresh;
        // Update last-seen on every successful forecast, not only on the first alert.
        seen = keys.ToDictionary(k => k, _ => now, StringComparer.Ordinal);
        if (!saveBlocked)
        {
            try
            {
                var json = JsonSerializer.Serialize(new Snapshot(1, seen));
                if (Encoding.UTF8.GetByteCount(json) <= MaxBytes)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                    SafeFile.WriteAllTextIfChanged(path, json);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            { Log.Write("Weather alert checkpoint not saved: " + ex.GetType().Name); }
        }
        return fresh;
    }
}
