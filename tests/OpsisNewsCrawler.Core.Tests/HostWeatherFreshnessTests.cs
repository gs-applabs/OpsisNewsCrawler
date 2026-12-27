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
        Assert.Equal(5, WeatherService.RefreshIntervalMinutes);
        Assert.True(WeatherService.CanReuseSnapshot(new[] { "athens" }, new[] { a }, now.AddMinutes(-5).AddTicks(1), now));
        Assert.False(WeatherService.CanReuseSnapshot(new[] { "athens" }, new[] { a }, now.AddMinutes(-5), now));
        Assert.False(WeatherService.CanReuseSnapshot(new[] { "athens" }, new[] { a }, now.AddMinutes(1), now));
    }

    [Fact]
    public void LiveIconRejectsAnotherCityRetainedAndExpiredReadings()
    {
        var a = Reading("athens", 20, Now.AddMinutes(-5));
        var p = Reading("patras", 25, Now);
        Assert.Equal(a, HostWeatherFreshness.ForLiveIcon("ATHENS", new[] { p, a }, Array.Empty<string>(), Now));
        Assert.Null(HostWeatherFreshness.ForLiveIcon("athens", new[] { p }, Array.Empty<string>(), Now));
        Assert.Null(HostWeatherFreshness.ForLiveIcon("athens", new[] { a }, new[] { "ATHENS" }, Now));
        Assert.Null(HostWeatherFreshness.ForLiveIcon("athens", new[] { a }, Array.Empty<string>(), Now.AddMinutes(31)));
        Assert.Null(HostWeatherFreshness.ForLiveIcon(null, new[] { a }, Array.Empty<string>(), Now));
    }

    [Fact]
    public void PresentationAgesWithoutAnyProviderReply()
    {
        var reading = Reading("athens", 20, Now);
        Assert.Equal(2, HostWeatherFreshness.DisplayState(reading, false, Now));
        Assert.Equal(1, HostWeatherFreshness.DisplayState(reading, true, Now));
        Assert.Equal(1, HostWeatherFreshness.DisplayState(reading, false, Now.AddMinutes(31)));
        Assert.Equal(0, HostWeatherFreshness.DisplayState(reading, false, Now.AddMinutes(121)));
        Assert.Equal(2, HostWeatherFreshness.DisplayState(reading with { Source = "MET Norway" }, false, Now.AddMinutes(45)));
    }

    [Fact]
    public void OpenMeteoRejectsWrongCityRowsAndDoesNotInventOptionalMeasurements()
    {
        var a=GreekCities.Find("athens")!;var p=GreekCities.Find("patras")!;
        object Node(GreekCity city,double code=1)=>new{latitude=city.Lat,longitude=city.Lon,current=new{
            time=Now.ToString("yyyy-MM-ddTHH:mm"),temperature_2m=20,wind_speed_10m=12,weather_code=code}};
        string Json(params object[] rows)=>System.Text.Json.JsonSerializer.Serialize(rows);
        Assert.Empty(WeatherService.ParseOpenMeteo(Json(Node(p),Node(a)),new[]{a,p},Now));
        Assert.Empty(WeatherService.ParseOpenMeteo(Json(Node(a)),new[]{a,p},Now));
        var result=WeatherService.ParseOpenMeteo(Json(Node(a),Node(p,1.5)),new[]{a,p},Now);
        var reading=Assert.Single(result);
        Assert.Equal("athens",reading.CityId);Assert.Equal(-1,reading.HumidityPercent);Assert.Equal(-1,reading.WindFromDegrees);
        Assert.Null(reading.PrecipitationMm);
    }
}
