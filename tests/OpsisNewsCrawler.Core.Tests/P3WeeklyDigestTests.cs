using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;
public sealed class P3WeeklyDigestTests
{
    [Fact] public void WeeklyDigestOnlyContainsChosenWeekAndEscapesMarkup()
    {
        var when=new DateTimeOffset(2026,11,23,12,0,0,TimeSpan.Zero);
        var items=new[]{
            new NewsItem("<bad>& headline","https://example.org/story","A",when,"<iframe>"),
            new NewsItem("Outside week","https://example.org/old","B",when.AddDays(-9))
        };
        var html=WeeklyDigest.Html(items,new DateOnly(2026,11,23),"Weekly");
        Assert.Contains("&lt;bad&gt;",html);
        Assert.DoesNotContain("<iframe>",html);
        Assert.DoesNotContain("Outside week",html);
    }

    [Fact]
    public void DigestMergesCurrentRevisionAndArchiveBeforePeriodAndTopicLimit()
    {
        var at=new DateTimeOffset(2020,1,7,12,0,0,TimeSpan.Zero);
        var day=DateOnly.FromDateTime(at.LocalDateTime);
        var old=new NewsItem("Old report","https://example.org/a","A",at);
        var newer=old with{Title="Athens corrected report"};
        var other=new NewsItem("Athens another report","https://example.org/b","B",at.AddDays(-2));
        var unrelated=new NewsItem("London","https://example.org/c","C",at);
        var topic=new TopicWatch{Id="test-athens",Name="Athens",Terms=new(){"Athens"}};
        var selected=NewsDigest.Select(new[]{newer,unrelated},new[]{old,other},day.AddDays(-6),day,
            new[]{topic},new TopicFilter(TopicIds:new HashSet<string>{topic.Id}));
        Assert.Equal(2,selected.Count);
        Assert.Contains(newer,selected);Assert.Contains(other,selected);Assert.DoesNotContain(old,selected);
        Assert.Equal(1,NewsDigest.Select(new[]{newer},new[]{old,other},day,day).Count);
        Assert.Contains("Content-Security-Policy",WeeklyDigest.Html(selected,day,"Weekly"));
    }

    [Fact]
    public void TopicArchiveSearchDoesNotDiscardOlderMatchesBeforeRanking()
    {
        var at=new DateTimeOffset(2020,1,7,12,0,0,TimeSpan.Zero);
        var rows=Enumerable.Range(0,1200).Select(i=>new NewsItem(i==1199?"Athens":"Other",
            "https://example.org/"+i,"A",at.AddSeconds(-i))).ToArray();
        var topic=new TopicWatch{Name="Athens",Terms=new(){"Athens"}};
        Assert.Single(NewsSearch.Find(rows,new NewsQuery(Topic:topic)));
        var many=Enumerable.Range(0,500).Select(i=>new NewsItem("Athens","https://example.org/"+i,"A",at.AddSeconds(-i))).ToArray();
        Assert.Equal(300,NewsDigest.Select(many,Array.Empty<NewsItem>(),DateOnly.FromDateTime(at.LocalDateTime),
            DateOnly.FromDateTime(at.LocalDateTime),new[]{topic},limit:300).Count);
    }
}
