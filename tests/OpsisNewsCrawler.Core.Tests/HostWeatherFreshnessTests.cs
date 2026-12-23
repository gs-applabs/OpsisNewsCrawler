using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class HostWeatherFreshnessTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);

    private static WeatherReading Reading(string city, double temp, DateTimeOffset at) =>
        new(city, temp, 60, 12, 0, 1, true, at);

    [Fact]
    public void FreshSharedWinsButExpiredSharedFallsBack()
    {
        var merged = HostWeatherFreshness.Merge(
            new[] { "athens", "patras" },
            new[] { Reading("athens", 99, Now.AddHours(-2)), Reading("patras", 12, Now.AddMinutes(-4)) },
            new[] { Reading("athens", 19, Now.AddMinutes(-3)), Reading("patras", 16, Now.AddMinutes(-2)) },
            Array.Empty<WeatherReading>(), Now);
        Assert.Equal(new[] { "athens", "patras" }, merged.Select(w => w.CityId));
        Assert.Equal(new[] { 19d, 12d }, merged.Select(w => w.TemperatureC));
    }

    [Fact]
    public void RetainedObservationsAreNeverClaimedFresh()
    {
        var old = Reading("athens", 15, Now.AddMinutes(-75));
        var merged = HostWeatherFreshness.Merge(
            new[] { "athens" }, Array.Empty<WeatherReading>(), Array.Empty<WeatherReading>(),
            new[] { old }, Now);
        Assert.Single(merged);
        Assert.True(HostWeatherFreshness.IsRetainedOnly(merged[0], Now));
    }

    [Fact]
    public void UnknownVeryOldAndFarFutureObservationsAreRejected()
    {
        Assert.False(HostWeatherFreshness.IsFresh(Reading("athens", 10, default), Now, TimeSpan.FromMinutes(30)));
        Assert.False(HostWeatherFreshness.IsFresh(Reading("athens", 10, Now.AddHours(-3)), Now, TimeSpan.FromMinutes(30)));
        Assert.False(HostWeatherFreshness.IsFresh(Reading("athens", 10, Now.AddMinutes(6)), Now, TimeSpan.FromMinutes(30)));
        Assert.False(HostWeatherFreshness.IsFresh(Reading("athens", 10, Now), Now, TimeSpan.FromMinutes(-1)));
    }

    [Fact]
    public void ChoosesNewestObservationWithinOneProviderAndPreservesRequestedOrder()
    {
        var result = HostWeatherFreshness.Merge(
            new[] { "PATras", "athens", "patras" },
            new[] { Reading("athens", 10, Now.AddMinutes(-15)),
                    Reading("athens", 11, Now.AddMinutes(-2)),
                    Reading("patras", 17, Now.AddMinutes(-1)) },
            Array.Empty<WeatherReading>(), Array.Empty<WeatherReading>(), Now);
        Assert.Equal(new[] { "patras", "athens" }, result.Select(x => x.CityId));
        Assert.Equal(new[] { 17d, 11d }, result.Select(x => x.TemperatureC));
    }

    [Theory]
    [InlineData("2026-12-23T07:45")]
    [InlineData("2026-12-23T07:45:00")]
    public void OpenMeteoGmtTimeIsNeverReinterpretedAsLocal(string value)
    {
        Assert.True(WeatherService.TryParseUtcObservation(value, out var at));
        Assert.Equal(new DateTimeOffset(2026, 12, 23, 7, 45, 0, TimeSpan.Zero), at);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("invalid")]
    public void MissingProviderTimeCannotBecomeNow(string? value)
    {
        Assert.False(WeatherService.TryParseUtcObservation(value, out _));
    }

    [Fact]
    public void HourlyMetNorwayForecastRemainsUsableForItsHourOnly()
    {
        var hourly = Reading("athens", 15, Now.AddMinutes(-45)) with { Source = "MET Norway" };
        Assert.True(HostWeatherFreshness.IsCurrent(hourly, Now));
        Assert.False(HostWeatherFreshness.IsCurrent(hourly, Now.AddMinutes(16)));
        Assert.False(HostWeatherFreshness.IsCurrent(hourly with { Source = "Open-Meteo" }, Now));
    }

    [Fact]
    public void RejectsImplausibleMeasurementsAndUnrequestedCities()
    {
        var result = HostWeatherFreshness.Merge(
            new[] { "athens" },
            new[] { Reading("athens", double.NaN, Now), Reading("other", 20, Now) },
            new[] { Reading("athens", 21, Now) },
            Array.Empty<WeatherReading>(), Now);
        Assert.Single(result);
        Assert.Equal(21, result[0].TemperatureC);
    }

    [Fact]
    public void PartialOrAgedWeatherCacheNeverSuppressesProviderRetry()
    {
        var now = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        var a = new WeatherReading("athens", 20, 50, 5, 0, 0, true, now.AddMinutes(-5), Source: "Open-Meteo");
        var p = a with { CityId = "patras" };
        Assert.True(WeatherService.CanReuseSnapshot(new[] { "athens", "patras" }, new[] { a, p }, now.AddMinutes(-1), now));
        Assert.False(WeatherService.CanReuseSnapshot(new[] { "athens", "patras" }, new[] { a }, now.AddMinutes(-1), now));
        Assert.False(WeatherService.CanReuseSnapshot(new[] { "athens" }, new[] { a with { At = now.AddMinutes(-31) } }, now.AddMinutes(-1), now));
        Assert.False(WeatherService.CanReuseSnapshot(new[] { "athens" }, new[] { a }, now.AddMinutes(-10), now));
    }
}
