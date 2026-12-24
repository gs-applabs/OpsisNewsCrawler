using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

/// <summary>NEWS-03 event-linked context: stored calendar entries inside a compared price period, nothing inferred.</summary>
public sealed class EconomicCalendarPeriodTests
{
    private static EconomicEvent At(string id, DateTimeOffset when, int impact = 1, DateOnly? scheduled = null) =>
        new(id, "Title " + id, "US", when, "Fixture", Impact: impact) { ScheduledDate = scheduled };

    private static readonly DateOnly From = new(2026, 3, 1), To = new(2026, 3, 31);

    [Fact]
    public void KeepsOnlyEntriesInsideTheInclusivePeriodOldestFirst()
    {
        var entries = new[]
        {
            At("after", new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero)),
            At("last", new DateTimeOffset(2026, 3, 31, 23, 59, 0, TimeSpan.Zero)),
            At("first", new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)),
            At("before", new DateTimeOffset(2026, 2, 28, 23, 59, 0, TimeSpan.Zero)),
        };
        var result = EconomicCalendar.InPeriod(entries, From, To);
        Assert.Equal(new[] { "first", "last" }, result.Select(e => e.Id).ToArray());
    }

    [Fact]
    public void PublishedDateWinsOverTheUtcAnchorAndSameDayOrdersByImpact()
    {
        var anchor = new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero); // anchor outside, published date inside
        var entries = new[]
        {
            At("dated", anchor, 1, new DateOnly(2026, 3, 10)),
            At("low", new DateTimeOffset(2026, 3, 10, 0, 0, 0, TimeSpan.Zero), 1),
            At("high", new DateTimeOffset(2026, 3, 10, 0, 0, 0, TimeSpan.Zero), 3),
        };
        var result = EconomicCalendar.InPeriod(entries, From, To);
        Assert.Equal("high", result[0].Id);
        Assert.Contains(result, e => e.Id == "dated");
        Assert.Equal(3, result.Count);
    }

    [Fact]
    public void ReversedPeriodAndEmptyCalendarGiveNothing()
    {
        var entry = At("x", new DateTimeOffset(2026, 3, 10, 0, 0, 0, TimeSpan.Zero));
        Assert.Empty(EconomicCalendar.InPeriod(new[] { entry }, To, From));
        Assert.Empty(EconomicCalendar.InPeriod(Array.Empty<EconomicEvent>(), From, To));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 3)]
    [InlineData(500, 50)]
    public void DisplayLimitIsBounded(int max, int expected)
    {
        var entries = Enumerable.Range(0, 80).Select(i =>
            At("e" + i.ToString("D2"), new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero).AddHours(i))).ToArray();
        Assert.Equal(expected, EconomicCalendar.InPeriod(entries, From, To, max).Count);
    }
}
