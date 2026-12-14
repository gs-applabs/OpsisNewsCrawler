using System.Globalization;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>
/// Which price and weather alerts are already shown, kept next to the settings file so that a restart of the program (or of Opsis)
/// does not show the same alert again. A price rule is identified by what it watches, so editing its limit makes it a new rule.
/// Use from the UI thread.
/// </summary>
public sealed class AlertStateStore
{
    public const string FileName = "alert-state.json";
    /// <summary>The weather forecast window: an alert not seen for longer than this is a new event.</summary>
    public static readonly TimeSpan WeatherMemory = TimeSpan.FromHours(12);
    private const int MaxPriceEntries = 400, MaxWeatherEntries = 100, MaxBytes = 256 * 1024;

    private sealed class Data
    {
        public Dictionary<string, DateTimeOffset> Price { get; set; } = new();
        public Dictionary<string, DateTimeOffset> Weather { get; set; } = new();
    }

    private readonly string path;
    private bool saveBlocked;
    private Data data = new();

    public AlertStateStore(string path)
    {
        this.path = path;
        Load();
    }

    public static string KeyOf(PriceAlert alert) => string.Join("|",
        alert.Source.ToString(), (alert.Market ?? "").ToUpperInvariant(), (alert.Code ?? "").ToUpperInvariant(),
        alert.Metric, alert.Above ? "above" : "below", alert.Threshold.ToString("G29", CultureInfo.InvariantCulture));

    /// <summary>Marks the rules that already fired (call before the rules are evaluated).</summary>
    public void Restore(IEnumerable<PriceAlert> alerts)
    {
        foreach (var alert in alerts)
        {
            if (!data.Price.TryGetValue(KeyOf(alert), out var observed)) continue;
            alert.Fired = true;
            if (alert.LastObservationAt is null || alert.LastObservationAt < observed) alert.LastObservationAt = observed;
        }
    }

    /// <summary>Remembers the state after an evaluation; removed and re-armed rules are forgotten.</summary>
    public void Capture(IEnumerable<PriceAlert> alerts)
    {
        var next = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (var alert in alerts.Where(a => a.Fired).Take(MaxPriceEntries))
        {
            var key = KeyOf(alert);
            // The time of the first observation is kept, so an unchanged state is not written again at every refresh.
            next[key] = data.Price.TryGetValue(key, out var first) ? first : alert.LastObservationAt ?? DateTimeOffset.UtcNow;
        }
        if (next.Count == data.Price.Count && next.All(p => data.Price.TryGetValue(p.Key, out var v) && v == p.Value)) return;
        data.Price = next;
        Save();
    }

    /// <summary>
    /// The keys of <paramref name="active"/> that are new: not active at the previous check, or not seen for <see cref="WeatherMemory"/>.
    /// The set of active warnings becomes exactly <paramref name="active"/>.
    /// </summary>
    public IReadOnlyList<string> UpdateWeather(IEnumerable<string> active, DateTimeOffset now)
    {
        var keys = active.Distinct(StringComparer.Ordinal).Take(MaxWeatherEntries).ToList();
        var fresh = keys.Where(k => !data.Weather.TryGetValue(k, out var seen) || now - seen > WeatherMemory).ToList();
        if (keys.Count == 0 && data.Weather.Count == 0) return fresh;
        data.Weather = keys.ToDictionary(k => k, _ => now, StringComparer.Ordinal);
        Save();
        return fresh;
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(path)) return;
            var loaded = BoundedLocalFile.ReadJson<Data>(path, MaxBytes);
            if (loaded is not null)
                data = new Data { Price = loaded.Price ?? new(), Weather = loaded.Weather ?? new() };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // A damaged file is kept aside; at worst an alert shows once more.
            saveBlocked = ex is not (JsonException or NotSupportedException) || !SafeFile.TryKeepAsBad(path);
        }
    }

    private void Save()
    {
        if (saveBlocked) return;
        try
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            SafeFile.WriteAllText(path, JsonSerializer.Serialize(data));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Alert state not saved: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
