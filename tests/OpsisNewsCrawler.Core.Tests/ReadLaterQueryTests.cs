using OpsisNewsCrawler.Core;
using Xunit;
namespace OpsisNewsCrawler.Core.Tests;
public class ReadLaterQueryTests
{
    static SavedArticle A(string title,string source,int day,string url="https://example.org/") =>
        new(title,url,source,new DateTimeOffset(2026,1,day,0,0,0,TimeSpan.Zero));
    [Fact] public void SearchAcrossFieldsAndSortWithoutMutatingSavedList()
    {
        var rows=new[]{A("Markets","BetaWire",2),A("Market update","AlphaWire",3),A("Weather","GammaWire",1)};
        Assert.Equal("Market update",Assert.Single(ReadLaterStore.Query(rows,"market alphawire",0)).Title);
        Assert.Equal(new[]{"Weather","Markets","Market update"},ReadLaterStore.Query(rows,"",1).Select(a=>a.Title));
        Assert.Equal(new[]{"Market update","Markets","Weather"},ReadLaterStore.Query(rows,"",2).Select(a=>a.Title));
        Assert.Equal("Markets",rows[0].Title);
    }
    [Fact] public void ClipboardTextExcludesNonWebLinks()
    {
        var text=ReadLaterStore.CopyText(new[]{A("good","source",1),A("bad","source",2,"file:///C:/test")});
        Assert.Contains("https://example.org/",text);Assert.DoesNotContain("file:",text);Assert.DoesNotContain("bad",text);
    }
}
