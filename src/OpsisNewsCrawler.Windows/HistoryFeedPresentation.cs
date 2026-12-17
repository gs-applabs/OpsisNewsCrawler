using System.Globalization;
using System.Text.RegularExpressions;
using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

internal static class HistoryFeedPresentation
{
    internal const string Key="san-simera";
    internal static bool IsHistory(string? key)=>string.Equals(key,Key,StringComparison.OrdinalIgnoreCase);
    internal static bool IsHistory(NewsItem item)=>IsHistory(item.PresentationFeedKey);
    internal sealed record HistoricalLine(string Title,int? Year);
    internal static string Compact(string text,DateTimeOffset date)=>Parse(text,date).Title;
    internal static HistoricalLine Parse(string text,DateTimeOffset date)
    {
        text=text.Trim();
        foreach(var culture in new[]{CultureInfo.GetCultureInfo("el-GR"),CultureInfo.GetCultureInfo("en-GB")})
        {
            string stamp=Regex.Escape(date.ToString("d MMMM",culture));
            string pattern=@"\A(?:(?<category>Γιορτάζουν σήμερα|Γεννήθηκαν σαν σήμερα|Πέθαναν σαν σήμερα|Celebrating today|Born on this day|Died on this day|Σαν σήμερα|On this day)\s*,\s*)?"+stamp+@"(?:\s+(?<year>-?\d{1,4}))?\s*:\s*(?<body>.+)\z";
            var m=Regex.Match(text,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
            if(!m.Success)continue;
            string category=m.Groups["category"].Value.ToLowerInvariant() switch
            {
                "γιορτάζουν σήμερα"=>"Ονομαστικές εορτές",
                "γεννήθηκαν σαν σήμερα"=>"Γεννήσεις",
                "πέθαναν σαν σήμερα"=>"Θάνατοι",
                "celebrating today"=>"Name days",
                "born on this day"=>"Births",
                "died on this day"=>"Deaths",
                _=>""
            };
            string year=m.Groups["year"].Value;
            int? historicalYear=int.TryParse(year,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int n)&&n!=0?n:null;
            if(year.StartsWith("-",StringComparison.Ordinal))year=year[1..]+(culture.TwoLetterISOLanguageName=="el"?" π.Χ.":" BC");
            return new((category.Length>0?category+" · ":"")+(year.Length>0?year+" — ":"")+m.Groups["body"].Value.Trim(),historicalYear);
        }
        foreach(string prefix in new[]{"Σαν σήμερα:","On this day:"})
            if(text.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&text.Length>prefix.Length)
                return new(text[prefix.Length..].TrimStart(),null);
        return new(text,null);
    }

    // Rich publishers need not embed their year in the headline. Use
    // structured metadata rather than guessing from numbers in the title.
    internal static string RichTitle(string text,DateTimeOffset date,int? year,string? language)
    {
        var parsed=Parse(text,date);
        if(year is null or 0||parsed.Year.HasValue)return parsed.Title;
        bool greek=language?.StartsWith("el",StringComparison.OrdinalIgnoreCase)??Loc.IsGreek;
        string label=year.Value<0?(-(long)year.Value).ToString(CultureInfo.InvariantCulture)+(greek?" π.Χ.":" BC"):
            year.Value.ToString(CultureInfo.InvariantCulture);
        if(parsed.Title.StartsWith(label+" — ",StringComparison.Ordinal)||
            parsed.Title.StartsWith(label+": ",StringComparison.Ordinal))return parsed.Title;
        return label+" — "+parsed.Title;
    }
    internal static string DayLabel(DateTimeOffset date)=>date.ToString("d MMMM",
        CultureInfo.GetCultureInfo(Loc.IsGreek?"el-GR":"en-GB"));
    internal static string GroupLabel(NewsItem item)=>item.Source+" · "+DayLabel(item.PublishedAt);
    internal static string DetailLabel(NewsItem item)=>GroupLabel(item)+
        (Loc.IsGreek?" · Χρονικολόγιο":" · Chronikologio");
}
