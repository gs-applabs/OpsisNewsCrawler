using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class HostWeatherPayloadTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ParsesValidCachedOpsisWeatherWithoutLocationOrNetwork()
    {
        const string json = """{"ok":true,"temp":20.4,"wind":11.5,"code":2,"windDir":210,"humidity":65,"isDay":true,"source":"Open-Meteo","observedAt":"2026-11-24T11:57:00Z"}""";
        var w = HostWeatherPayload.Parse("athens", json, Now);
        Assert.NotNull(w);
        Assert.Equal("athens", w.CityId);
        Assert.Equal(20.4, w.TemperatureC);
        Assert.Equal(65, w.HumidityPercent);
        Assert.Equal("Open-Meteo", w.Source);
    }

    [Theory]
    [InlineData("""{"ok":false,"temp":20,"wind":8,"code":0,"observedAt":"2026-11-24T11:57:00Z"}""")]
    [InlineData("""{"ok":true,"stale":true,"temp":20,"wind":8,"code":0,"observedAt":"2026-11-24T11:57:00Z"}""")]
    [InlineData("""{"ok":true,"temp":75,"wind":8,"code":0,"observedAt":"2026-11-24T11:57:00Z"}""")]
    [InlineData("""{"ok":true,"temp":20,"wind":8,"code":0,"observedAt":"2026-11-24T11:00:00Z"}""")]
    [InlineData("""{"ok":true,"temp":20,"wind":8,"code":0,"observedAt":"2026-11-24T13:00:00Z"}""")]
    [InlineData("""{"ok":true,"temp":"20","wind":8,"code":0,"observedAt":"2026-11-24T11:57:00Z"}""")]
    [InlineData("""{"ok":true,"temp":20,"wind":8,"code":0}""")]
    [InlineData("""{"broken":""")]
    public void RejectsInvalidOrStalePayload(string json) =>
        Assert.Null(HostWeatherPayload.Parse("athens", json, Now));

    [Fact]
    public void SharedSpectrumPayloadKeepsRichWeatherFields()
    {
        const string json = """{"ok":true,"temp":20,"wind":8,"code":0,"gust":30,"precip":1.5,"cloud":60,"source":"Open-Meteo","observedAt":"2026-11-24T11:57:00Z"}""";
        var reading = Assert.IsType<WeatherReading>(HostWeatherPayload.Parse("athens", json, Now));
        Assert.Equal(30d, reading.GustsKmh);
        Assert.Equal(1.5d, reading.PrecipitationMm);
        Assert.Equal(60, reading.CloudPercent);
    }

    [Fact]
    public void UnknownOptionalSpectrumFieldsRemainUnknown()
    {
        const string json = """{"ok":true,"temp":20,"wind":8,"code":0,"gust":-1,"precip":-1,"cloud":101,"observedAt":"2026-11-24T11:57:00Z"}""";
        var reading = Assert.IsType<WeatherReading>(HostWeatherPayload.Parse("athens", json, Now));
        Assert.Null(reading.GustsKmh);
        Assert.Null(reading.PrecipitationMm);
        Assert.Null(reading.CloudPercent);
        Assert.Equal(-1,reading.HumidityPercent);
        Assert.Equal(-1,reading.WindFromDegrees);
    }

    [Fact]
    public void FractionalWeatherCodeIsRejected()
    {
        const string json = """{"ok":true,"temp":20,"wind":8,"code":2.5,"observedAt":"2026-11-24T11:57:00Z"}""";
        Assert.Null(HostWeatherPayload.Parse("athens", json, Now));
    }

    [Fact]
    public void SharedHourlyModelUsesSameFreshnessPolicyAsDirectFallback()
    {
        const string json = """{"ok":true,"temp":20,"wind":8,"code":0,"source":"MET Norway","observedAt":"2026-11-24T11:15:00Z"}""";
        Assert.NotNull(HostWeatherPayload.Parse("athens", json, Now));
        Assert.Null(HostWeatherPayload.Parse("athens", json, Now.AddMinutes(16)));
    }

    [Fact]
    public void PartialHostCoverageRequestsOnlyMissingCitiesAndPreservesOrder()
    {
        WeatherReading Reading(string id, double temp) => new(id, temp, 65, 8, 0, 0, true, Now);
        var requested = new[] { "athens", "patra", "larisa", "athens" };
        var shared = new[] { Reading("athens", 20) };
        Assert.Equal(new[] { "patra", "larisa" }, HostWeatherPayload.MissingCities(requested, shared));
        var merged = HostWeatherPayload.Merge(requested, shared,
            new[] { Reading("patra", 17), Reading("athens", 99), Reading("unselected", 1) },
            new[] { Reading("larisa", 15), Reading("patra", 12) });
        Assert.Equal(new[] { "athens", "patra", "larisa" }, merged.Select(r => r.CityId));
        Assert.Equal(new double[] { 20, 17, 15 }, merged.Select(r => r.TemperatureC));
    }
}
