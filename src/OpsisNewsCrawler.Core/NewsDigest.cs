using System.Globalization;
using System.Net;
using System.Text;

namespace OpsisNewsCrawler.Core;

/// <summary>Bounded offline digest, shared daily and weekly presentation.
/// Every entry is an observed feed report, not a generated article.</summary>
public static class NewsDigest
{
    internal static bool InPeriod(NewsItem item,DateOnly first,DateOnly last)
    {
        if(item.Kind!=NewsItemKind.News||item.PublishedAt.Year<1970)return false;
        var day=DateOnly.FromDateTime(item.PublishedAt.LocalDateTime);
        return day>=first&&day<=last;
    }

    /// <summary>Merge available live and archived reports, prefer current
    /// feed revision at an identical URL, then apply period/topic filter
    /// before the export limit. Distinct publishers/URLs are preserved.</summary>
    public static IReadOnlyList<NewsItem> Select(IEnumerable<NewsItem> live,IEnumerable<NewsItem> archived,
        DateOnly first,DateOnly last,IEnumerable<TopicWatch>? topics=null,TopicFilter? filter=null,int limit=300)
    {
        if(last<first)return Array.Empty<NewsItem>();
        var candidates=live.Take(NewsSearch.MaxScannedNews)
            .Concat(archived.Take(NewsArchive.MaxItems))
            .Where(n=>n.Kind==NewsItemKind.News&&!string.IsNullOrWhiteSpace(n.Title))
            .Where(n=>InPeriod(n,first,last))
            .DistinctBy(StoryGrouping.ReportId,StringComparer.Ordinal)
            .OrderByDescending(n=>n.PublishedAt).Take(NewsSearch.MaxScannedNews).ToArray();
        if(topics is not null)
        {
            var matched=TopicMatcher.MatchedItems(candidates,topics,filter);
            candidates=candidates.Where(matched.Contains).ToArray();
        }
        return candidates.Take(Math.Clamp(limit,1,300)).ToArray();
    }

    public static string Html(IEnumerable<NewsItem> items,DateOnly day,string title,int limit=120,string? scope=null)=>
        Render(items,day,day,title,limit,scope);

    internal static string Render(IEnumerable<NewsItem> items,DateOnly first,DateOnly last,string title,int limit,string? scope)
    {
        var rows=Select(items,Array.Empty<NewsItem>(),first,last,limit:limit);
        var publisherCount=rows.Select(BreakingEngine.Publisher).Select(PublisherIdentity.Canonical)
            .Where(p=>p.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        static string H(string? text)=>WebUtility.HtmlEncode(text??"");
        var h=new StringBuilder("<!doctype html><html lang=\"").Append(H(Loc.Language))
            .Append("\" dir=\"").Append(Loc.IsRtl?"rtl":"ltr").Append("\"><head><meta charset=\"utf-8\">")
            .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
            .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'\">")
            .Append("<title>").Append(H(title)).Append("</title>")
            .Append("<style>:root{color-scheme:light dark}body{font:16px system-ui,sans-serif;max-width:850px;margin:2rem auto;padding:0 1rem;line-height:1.55}h1{border-bottom:2px solid #1472a6;padding-bottom:.4em}article{border-bottom:1px solid #8885;padding:1em 0;overflow-wrap:anywhere}h2{font-size:1.15rem}.meta,footer{font-size:.86em;opacity:.8}a{color:inherit;text-decoration:underline}a:focus-visible{outline:2px solid currentColor}@media print{body{margin:0;max-width:none;color:#000;background:#fff}article{break-inside:avoid}}</style></head><body><main><h1>")
            .Append(H(title)).Append("</h1><p>").Append(first.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture));
        if(last!=first)h.Append(" – ").Append(last.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture));
        h.Append(" · ").Append(H(Loc.T("intelDetail.reports",rows.Count,publisherCount,"").TrimEnd(' ','·'))).Append("</p>");
        if(!string.IsNullOrWhiteSpace(scope))h.Append("<p>").Append(H(scope)).Append("</p>");
        if(rows.Count==0)h.Append("<p>").Append(H(Loc.T("analyticsR5.notEnough"))).Append("</p>");
        foreach(var item in rows)
        {
            h.Append("<article><div class=\"meta\">").Append(H(item.Source)).Append(" · ")
                .Append(item.PublishedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm zzz",CultureInfo.InvariantCulture)).Append("</div><h2>");
            bool allowed=Uri.TryCreate(item.Url,UriKind.Absolute,out var uri)&&uri.Scheme==Uri.UriSchemeHttps&&NetGuard.IsPublicHttpUrl(item.Url);
            if(allowed)h.Append("<a rel=\"noopener noreferrer\" href=\"").Append(H(uri!.AbsoluteUri)).Append("\">");
            h.Append(H(item.Title));
            if(allowed)h.Append("</a>");
            h.Append("</h2><p>").Append(H(item.Summary)).Append("</p></article>");
        }
        return h.Append("</main><footer>").Append(H(Loc.T("intelR5.source"))).Append(" · ")
            .Append(H(Loc.T("app.name"))).Append("</footer></body></html>").ToString();
    }

    public static void SaveHtml(string filePath,IEnumerable<NewsItem> items,DateOnly day,string title,string? scope=null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var folder=Path.GetDirectoryName(Path.GetFullPath(filePath))!;
        Directory.CreateDirectory(folder);
        SafeFile.WriteAllText(filePath,Html(items,day,title,scope:scope));
    }
}
