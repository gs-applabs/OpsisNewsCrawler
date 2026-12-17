using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class WeatherAlertCheckpointTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(folder, "weather.json");
    public WeatherAlertCheckpointTests() => Directory.CreateDirectory(folder);
    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public void RestartSuppressesExistingWarningUntilClearedOrExpired()
    {
        var now = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
        Assert.Single(new WeatherAlertCheckpoint(FilePath).Update(new[] { "athens:wind" }, now));
        Assert.Empty(new WeatherAlertCheckpoint(FilePath).Update(new[] { "athens:wind" }, now.AddMinutes(30)));
        var current = new WeatherAlertCheckpoint(FilePath);
        Assert.Equal(new[] { "athens:rain" }, current.Update(new[] { "athens:wind", "athens:rain" }, now.AddHours(1)));
        Assert.Empty(current.Update(Array.Empty<string>(), now.AddHours(2)));
        Assert.Single(new WeatherAlertCheckpoint(FilePath).Update(new[] { "athens:wind" }, now.AddHours(3)));
        Assert.Single(new WeatherAlertCheckpoint(FilePath).Update(new[] { "athens:wind" }, now.AddDays(3)));
    }

    [Fact]
    public void ProfileIsolationAndUnknownSchemaPreservation()
    {
        var now = DateTimeOffset.UtcNow;
        File.WriteAllText(FilePath, "{\"Schema\":99,\"Weather\":{}}");
        Assert.Single(new WeatherAlertCheckpoint(FilePath).Update(new[] { "athens:wind" }, now));
        Assert.Contains("99", File.ReadAllText(FilePath));
        var other = Path.Combine(folder, "other.json");
        Assert.Single(new WeatherAlertCheckpoint(other).Update(new[] { "athens:wind" }, now));
        Assert.Empty(new WeatherAlertCheckpoint(other).Update(new[] { "athens:wind" }, now.AddMinutes(1)));
    }
}
