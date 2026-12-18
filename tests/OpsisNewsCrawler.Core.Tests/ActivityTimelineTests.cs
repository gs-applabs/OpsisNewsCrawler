using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public class ActivityTimelineTests
{
    [Fact]
    public void BoundedAndDeduplicatedAcrossOrigins()
    {
        var timeline = new ActivityTimeline();
        var now = DateTimeOffset.UnixEpoch;
        for (var i = 0; i < 510; i++)
            timeline.Add(new TimelineEvent(i.ToString(), "Title", "Calendar", now.AddMinutes(i), null, "A", null));
        Assert.Equal(ActivityTimeline.MaxEntries, timeline.Snapshot().Count);
        var latest = timeline.Snapshot()[0];
        Assert.False(timeline.Add(latest));
        Assert.False(timeline.Add(latest with { At = now }));
        Assert.True(timeline.Add(latest with { Origin = "B" }));
        Assert.Equal(2, timeline.Snapshot().Count(x => x.Key == latest.Key));
        var reloaded = new ActivityTimeline();
        reloaded.Load(timeline.Snapshot());
        Assert.Equal(timeline.Snapshot().Select(x => x.Key), reloaded.Snapshot().Select(x => x.Key));
        Assert.False(new AppConfig().ArchiveSuiteActivity);
    }
}
