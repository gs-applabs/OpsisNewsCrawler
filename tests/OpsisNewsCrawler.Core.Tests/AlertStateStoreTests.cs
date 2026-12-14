using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class AlertStateStoreTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private string File_ => Path.Combine(folder, AlertStateStore.FileName);
    private static readonly QuoteInstrument Instrument = new(QuoteSource.Yahoo, "ABC", "ABC", "A", "A", "€", enabled: true);

    public AlertStateStoreTests() => Directory.CreateDirectory(folder);
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

    private static PriceAlert Rule(decimal threshold = 100) => new() { Source = Instrument.Source, Code = Instrument.Code, Threshold = threshold };
    private static List<(PriceAlert Alert, MarketQuote Quote)> Check(AlertStateStore store, PriceAlert rule, decimal price, DateTimeOffset at)
    {
        store.Restore(new[] { rule });
        var hits = PriceAlertCheck.Evaluate(new[] { rule }, new[] { (Instrument, new MarketQuote("ABC", "A", price, null, at)) });
        store.Capture(new[] { rule });
        return hits;
    }

    [Fact] public void FiredPriceAlertStaysSilentAfterRestartAndRearms()
    {
        var now = DateTimeOffset.UtcNow.AddMinutes(-10);
        Assert.Single(Check(new AlertStateStore(File_), Rule(), 110, now));

        // A new program start: fresh rule objects, same settings.
        var restarted = new AlertStateStore(File_);
        var rule = Rule();
        Assert.Empty(Check(restarted, rule, 120, now.AddMinutes(1)));
        Assert.True(rule.Fired);
        // An older observation from a slow provider cannot re-arm it after the restart either.
        Assert.Empty(Check(new AlertStateStore(File_), Rule(), 50, now.AddMinutes(-1)));
        Assert.Empty(Check(new AlertStateStore(File_), Rule(), 110, now.AddMinutes(2)));
        // The price goes back: the rule re-arms, and the next crossing is shown once.
        Assert.Empty(Check(restarted, rule, 90, now.AddMinutes(3)));
        Assert.Single(Check(new AlertStateStore(File_), Rule(), 110, now.AddMinutes(4)));
    }

    [Fact] public void EditedLimitIsANewRuleAndAStaleCloneDoesNotRefire()
    {
        var now = DateTimeOffset.UtcNow.AddMinutes(-10);
        var store = new AlertStateStore(File_);
        Assert.Single(Check(store, Rule(), 110, now));
        // The settings window applies a clone taken before the alert fired.
        Assert.Empty(Check(store, Rule(), 111, now.AddMinutes(1)));
        Assert.Single(Check(store, Rule(105), 111, now.AddMinutes(2)));
        Assert.Equal(AlertStateStore.KeyOf(Rule(100m)), AlertStateStore.KeyOf(Rule(100.00m)));
    }

    [Fact] public void UnchangedStateIsNotRewrittenAndRemovedRulesAreForgotten()
    {
        var now = DateTimeOffset.UtcNow.AddMinutes(-10);
        var store = new AlertStateStore(File_);
        Check(store, Rule(), 110, now);
        var stamp = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(File_, stamp);
        Check(store, Rule(), 115, now.AddMinutes(1));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(File_));
        store.Capture(Array.Empty<PriceAlert>());
        Assert.Single(Check(new AlertStateStore(File_), Rule(), 110, now.AddMinutes(2)));
    }

    [Fact] public void WeatherWarningShowsOnceAcrossRestartsUntilItPasses()
    {
        var now = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(new[] { "athens:wind" }, new AlertStateStore(File_).UpdateWeather(new[] { "athens:wind" }, now));
        Assert.Empty(new AlertStateStore(File_).UpdateWeather(new[] { "athens:wind" }, now.AddMinutes(30)));
        var store = new AlertStateStore(File_);
        Assert.Equal(new[] { "athens:rain" }, store.UpdateWeather(new[] { "athens:wind", "athens:rain" }, now.AddHours(1)));
        Assert.Empty(store.UpdateWeather(Array.Empty<string>(), now.AddHours(2)));   // passed
        Assert.Single(store.UpdateWeather(new[] { "athens:wind" }, now.AddHours(3)));
        // The program was off for days: the same kind of warning is a new event.
        Assert.Single(new AlertStateStore(File_).UpdateWeather(new[] { "athens:wind" }, now.AddDays(3)));
    }

    [Fact] public void DamagedStateIsKeptAsideAndAlertsStillWork()
    {
        File.WriteAllText(File_, "{broken");
        var store = new AlertStateStore(File_);
        Assert.Single(Check(store, Rule(), 110, DateTimeOffset.UtcNow));
        Assert.True(File.Exists(File_ + ".bad"));
        Assert.Empty(Check(new AlertStateStore(File_), Rule(), 110, DateTimeOffset.UtcNow));
    }
}
