using System.Globalization;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>One severe-weather warning for the user's area. Kind is a stable id ("storm", "wind", "rain", "snow", "heat", "cold").</summary>
public sealed record WeatherAlert(string Kind, string TextEl, string TextEn, DateTimeOffset From);

/// <summary>
/// Severe-weather warnings worked out from the Open-Meteo hourly forecast (next 12 hours) of one place. They are NOT the official
/// bulletin of the national weather service: they are a computed warning from forecast values, and the app says so.
/// </summary>
public static class WeatherAlerts
{
    public const double GustKmh = 75;          // about Beaufort 9
    public const double HeavyRainMmPerHour = 10;
    public const double HeavyRainMmTotal = 40;
    public const double HeatC = 40;
    public const double ColdC = -3;

    /// <summary>Pure rule set. The arrays have one entry per hour; NaN = no value. Never throws for unequal lengths.</summary>
    public static List<WeatherAlert> Evaluate(IReadOnlyList<DateTimeOffset> times, IReadOnlyList<double> temperature,
        IReadOnlyList<double> precipitation, IReadOnlyList<double> gusts, IReadOnlyList<int> codes)
    {
        var result = new List<WeatherAlert>();
        var n = new[] { times.Count, temperature.Count, precipitation.Count, gusts.Count, codes.Count }.Min();
        if (n == 0) return result;
        var culture = CultureInfo.GetCultureInfo("el-GR");

        int First(Func<int, bool> test)
        {
            for (var i = 0; i < n; i++) if (test(i)) return i;
            return -1;
        }

        var storm = First(i => codes[i] is 95 or 96 or 99);
        if (storm >= 0)
            result.Add(new WeatherAlert("storm", "Καταιγίδες με κεραυνούς", "Thunderstorms", times[storm]));

        var windIndex = First(i => double.IsFinite(gusts[i]) && gusts[i] >= GustKmh);
        if (windIndex >= 0)
        {
            var max = Enumerable.Range(0, n).Where(i => double.IsFinite(gusts[i])).Max(i => gusts[i]);
            result.Add(new WeatherAlert("wind", $"Ισχυροί άνεμοι, ριπές έως {max.ToString("0", culture)} km/h", $"Strong winds, gusts up to {max.ToString("0", culture)} km/h", times[windIndex]));
        }

        var rainValues = Enumerable.Range(0, n).Where(i => double.IsFinite(precipitation[i]) && precipitation[i] >= 0).ToList();
        var rainHour = First(i => double.IsFinite(precipitation[i]) && precipitation[i] >= 0 && precipitation[i] >= HeavyRainMmPerHour);
        var rainTotal = rainValues.Sum(i => precipitation[i]);
        if (rainHour >= 0 || rainTotal >= HeavyRainMmTotal)
        {
            var at = rainHour >= 0 ? times[rainHour] : times[rainValues.First(i => precipitation[i] > 0)];
            result.Add(new WeatherAlert("rain", $"Έντονες βροχοπτώσεις, περίπου {rainTotal.ToString("0", culture)} mm τις επόμενες ώρες", $"Heavy rain, about {rainTotal.ToString("0", culture)} mm in the next hours", at));
        }

        var snow = First(i => codes[i] is >= 71 and <= 77 or 85 or 86);
        if (snow >= 0)
            result.Add(new WeatherAlert("snow", "Χιονόπτωση", "Snowfall", times[snow]));

        var heat = First(i => double.IsFinite(temperature[i]) && temperature[i] >= HeatC);
        if (heat >= 0)
            result.Add(new WeatherAlert("heat", $"Καύσωνας, θερμοκρασία έως {temperature.Take(n).Where(t => double.IsFinite(t)).Max().ToString("0", culture)} °C", $"Heat wave, up to {temperature.Take(n).Where(t => double.IsFinite(t)).Max().ToString("0", CultureInfo.InvariantCulture)} °C", times[heat]));

        var cold = First(i => double.IsFinite(temperature[i]) && temperature[i] <= ColdC);
        if (cold >= 0)
            result.Add(new WeatherAlert("cold", $"Παγετός, θερμοκρασία έως {temperature.Take(n).Where(t => double.IsFinite(t)).Min().ToString("0", culture)} °C", $"Frost, down to {temperature.Take(n).Where(t => double.IsFinite(t)).Min().ToString("0", CultureInfo.InvariantCulture)} °C", times[cold]));

        return result;
    }

    /// <summary>Reads the "hourly" object of an Open-Meteo answer and applies <see cref="Evaluate"/>. Null when the answer cannot be read.</summary>
    public static List<WeatherAlert>? ParseAndEvaluate(string json) => ParseAndEvaluate(json, null);

    // Keep deterministic fixture parsing available; live data must additionally cover the actual forecast horizon.
    public static List<WeatherAlert>? ParseAndEvaluate(string json, DateTimeOffset? now,bool requireCompleteHorizon=false)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("hourly", out var hourly) || hourly.ValueKind != JsonValueKind.Object) return null;
            var offset = TimeSpan.Zero;
            if (root.TryGetProperty("utc_offset_seconds", out var off))
            {
                if (off.ValueKind != JsonValueKind.Number || !off.TryGetInt32(out int seconds) ||
                    seconds < -50400 || seconds > 50400 || seconds % 60 != 0) return null;
                offset = TimeSpan.FromSeconds(seconds);
            }

            if (!hourly.TryGetProperty("time", out var timeArray) || timeArray.ValueKind != JsonValueKind.Array || timeArray.GetArrayLength() is < 1 or > 12) return null;
            var times = new List<DateTimeOffset>();
            foreach (var e in timeArray.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.String ||
                    !DateTime.TryParseExact(e.GetString(), new[] { "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss" },
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) return null;
                var timestamp = new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Unspecified), offset);
                if (times.Count > 0 && timestamp <= times[^1]) return null;
                times.Add(timestamp);
            }
            if(times.Count==0)return null;
            if(requireCompleteHorizon&&(times.Count!=12||times.Zip(times.Skip(1)).Any(p=>p.Second-p.First!=TimeSpan.FromHours(1))))
                return null;
            if (now is { } current &&
                (times[0] < current.AddHours(-1) || times[0] > current.AddHours(1) ||
                 times[^1] > current.AddHours(12) || times[^1] < current)) return null;
            List<double>? Numbers(string name)
            {
                if (!hourly.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array ||
                    arr.GetArrayLength() != times.Count) return null;
                return arr.EnumerateArray().Select(e =>
                    e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out double value) && double.IsFinite(value)
                        ? value : double.NaN).ToList();
            }
            var temperature = Numbers("temperature_2m");
            var precipitation = Numbers("precipitation");
            var gusts = Numbers("wind_gusts_10m");
            var rawCodes = Numbers("weather_code");
            if (temperature is null || precipitation is null || gusts is null || rawCodes is null) return null;
            // A completely missing observation category is not a valid all-clear forecast.
            if (!temperature.Any(double.IsFinite) || !precipitation.Any(d => double.IsFinite(d) && d >= 0) ||
                !gusts.Any(d => double.IsFinite(d) && d >= 0) || !rawCodes.Any(d => d >= 0 && d <= 99 && d == Math.Truncate(d))) return null;
            // A partial series cannot establish that an existing warning ended.
            if(requireCompleteHorizon&&(temperature.Any(t=>!double.IsFinite(t)||t is <-100 or >70)||
                precipitation.Any(t=>!double.IsFinite(t)||t is <0 or >500)||
                gusts.Any(t=>!double.IsFinite(t)||t is <0 or >500)||
                rawCodes.Any(t=>!double.IsFinite(t)||t is <0 or >99||t!=Math.Truncate(t))))return null;
            var codes = rawCodes.Select(d => d >= 0 && d <= 99 && d == Math.Truncate(d) ? (int)d : 0).ToList();
            return Evaluate(times, temperature, precipitation, gusts, codes);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or FormatException or OverflowException)
        {
            return null;
        }
    }
}

/// <summary>Asks Open-Meteo (free for non-commercial use, CC BY 4.0, no key) for the next hours of one place.</summary>
public sealed class WeatherAlertService
{
    private readonly HttpClient http = QuoteHttp.Create();

    /// <summary>The warnings for the place, an empty list when there are none, or null when the request failed.</summary>
    public async Task<List<WeatherAlert>?> FetchAsync(GreekCity city, CancellationToken ct)
    {
        var url = "https://api.open-meteo.com/v1/forecast?latitude=" + city.Lat.ToString("0.####", CultureInfo.InvariantCulture) +
                  "&longitude=" + city.Lon.ToString("0.####", CultureInfo.InvariantCulture) +
                  "&hourly=temperature_2m,precipitation,wind_gusts_10m,weather_code&forecast_hours=12&wind_speed_unit=kmh&timezone=GMT";
        try
        {
            using var limit = QuoteHttp.Limit(ct, 20);
            var json = await http.GetStringAsync(url, limit.Token).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            return WeatherAlerts.ParseAndEvaluate(json,DateTimeOffset.UtcNow,requireCompleteHorizon:true);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or FormatException)
        {
            if (!ct.IsCancellationRequested) Log.Write($"Weather alerts: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }
}
