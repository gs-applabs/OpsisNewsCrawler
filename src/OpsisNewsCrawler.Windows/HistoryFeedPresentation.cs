using System.Globalization;
using System.Text.RegularExpressions;
using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

internal static class HistoryFeedPresentation
{
    internal const string Key="san-simera";
    internal static bool IsHistory(string? key)=>string.Equals(key,Key,StringComparison.OrdinalIgnoreCase);
    internal static bool IsHistory(NewsItem item)=>IsHistory(item.PresentationFeedKey);
    internal static string Compact(string text,DateTimeOffset date)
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
            if(year.StartsWith("-",StringComparison.Ordinal))year=year[1..]+(culture.TwoLetterISOLanguageName=="el"?" π.Χ.":" BC");
            return (category.Length>0?category+" · ":"")+(year.Length>0?year+" — ":"")+m.Groups["body"].Value.Trim();
        }
        foreach(string prefix in new[]{"Σαν σήμερα:","On this day:"})
            if(text.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&text.Length>prefix.Length)
                return text[prefix.Length..].TrimStart();
        return text;
    }
    internal static string DayLabel(DateTimeOffset date)=>date.ToString("d MMMM",
        CultureInfo.GetCultureInfo(Loc.IsGreek?"el-GR":"en-GB"));
    internal static string GroupLabel(NewsItem item)=>item.Source+" · "+DayLabel(item.PublishedAt);
    internal static string DetailLabel(NewsItem item)=>GroupLabel(item)+
        (Loc.IsGreek?" · Χρονικολόγιο":" · Chronikologio");
}
