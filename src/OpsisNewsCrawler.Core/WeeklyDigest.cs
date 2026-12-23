namespace OpsisNewsCrawler.Core;

/// <summary>Existing weekly export uses the same offline renderer and selection
/// as the daily digest; no independent export engine or background delivery.</summary>
public static class WeeklyDigest
{
    public static string Html(IEnumerable<NewsItem> items,DateOnly ending,string heading,int maxStories=200,string? scope=null)=>
        NewsDigest.Render(items,ending.AddDays(-6),ending,heading,maxStories,scope);
}
