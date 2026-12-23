namespace OpsisNewsCrawler.Core;

/// <summary>
/// Safe selection of weather readings received from Spectrum, a fallback provider, or
/// a previous refresh. An unknown timestamp is never treated as a current observation.
/// This is a new opt-in policy; the legacy merge remains available for existing callers.
/// </summary>
public static class HostWeatherFreshness
{
    public static bool IsFresh(WeatherReading reading, DateTimeOffset now, TimeSpan maximumAge)
    {
        if (maximumAge < TimeSpan.Zero || reading.At == default)
            return false;
        var age = now - reading.At;
        return age >= TimeSpan.FromMinutes(-5) && age <= maximumAge &&
               double.IsFinite(reading.TemperatureC) &&
               reading.TemperatureC is >= -100 and <= 70 &&
               double.IsFinite(reading.WindKmh)&&reading.WindKmh is >=0 and <=400&&
               reading.Code is >=0 and <=99&&reading.HumidityPercent is >=-1 and <=100&&
               reading.WindFromDegrees is >=-1 and <=360;
    }

    /// <summary>Hourly MET Norway model steps remain valid within their hour; other current readings have a 30-minute limit.</summary>
    public static bool IsCurrent(WeatherReading reading, DateTimeOffset now) =>
        IsFresh(reading, now, string.Equals(reading.Source, "MET Norway", StringComparison.OrdinalIgnoreCase)
            ? TimeSpan.FromMinutes(60) : TimeSpan.FromMinutes(30));

    /// <summary>
    /// Pick one valid reading per requested city in the order: Spectrum shared,
    /// independent fallback, previous snapshot. Shared and fallback readings
    /// must be fresh. A previous reading can be retained for at most 2 hours,
    /// but must be labelled stale by the UI and never shown as live.
    /// </summary>
    public static IReadOnlyList<WeatherReading> Merge(
        IEnumerable<string> requested,
        IEnumerable<WeatherReading> shared,
        IEnumerable<WeatherReading> fallback,
        IEnumerable<WeatherReading> previous,
        DateTimeOffset now,
        TimeSpan? liveAge = null,
        TimeSpan? previousAge = null)
    {
        var currentLimit = liveAge ?? TimeSpan.FromMinutes(30);
        var previousLimit = previousAge ?? TimeSpan.FromHours(2);
        var currentShared = FirstPerCity(shared, now, currentLimit, liveAge is null);
        var currentFallback = FirstPerCity(fallback, now, currentLimit, liveAge is null);
        var retained = FirstPerCity(previous, now, previousLimit);

        var result = new List<WeatherReading>();
        foreach (var cityId in requested.Where(id => !string.IsNullOrWhiteSpace(id))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (currentShared.TryGetValue(cityId, out var value) ||
                currentFallback.TryGetValue(cityId, out value) ||
                retained.TryGetValue(cityId, out value))
                result.Add(value);
        }
        return result;
    }

    /// <summary>The animated icon is explicitly for the first configured city.
    /// No substitution of another city, cached failed refresh, or obsolete measurement.</summary>
    public static WeatherReading? ForLiveIcon(string? firstCity, IEnumerable<WeatherReading> readings,
        IEnumerable<string> retainedCities, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(firstCity) ||
            retainedCities.Contains(firstCity, StringComparer.OrdinalIgnoreCase)) return null;
        return readings.Where(r => string.Equals(r.CityId, firstCity, StringComparison.OrdinalIgnoreCase) &&
            IsCurrent(r, now)).OrderByDescending(r => r.At).FirstOrDefault();
    }

    /// <summary>Presentation state for existing bars: 0 unavailable, 1 retained, 2 current.
    /// No network or timestamp replacement. Used for minute-level age transitions.</summary>
    public static int DisplayState(WeatherReading reading, bool retained, DateTimeOffset now)
        => !IsFresh(reading, now, TimeSpan.FromHours(2)) ? 0 : retained || !IsCurrent(reading, now) ? 1 : 2;

    /// <summary>Previous data is display-only, not an all-clear or fresh report.</summary>
    public static bool IsRetainedOnly(WeatherReading reading, DateTimeOffset now, TimeSpan? liveAge = null) =>
        !(liveAge is { } age ? IsFresh(reading, now, age) : IsCurrent(reading, now));

    private static Dictionary<string, WeatherReading> FirstPerCity(
        IEnumerable<WeatherReading> readings, DateTimeOffset now, TimeSpan maxAge, bool providerAware = false)
    {
        var result = new Dictionary<string, WeatherReading>(StringComparer.OrdinalIgnoreCase);
        foreach (var reading in readings)
        {
            if (string.IsNullOrWhiteSpace(reading.CityId) || !(providerAware ? IsCurrent(reading, now) : IsFresh(reading, now, maxAge)))
                continue;
            if (!result.TryGetValue(reading.CityId, out var existing) || reading.At > existing.At)
                result[reading.CityId] = reading;
        }
        return result;
    }
}
