using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>An explicitly imported or manually entered economic event, not a live verified release feed.</summary>
public sealed record EconomicEvent(string Id, string Title, string Country, DateTimeOffset StartsAt,
    string Source, string? Url = null, int Impact = 0, string? Actual = null, string? Forecast = null,
    string? Previous = null)
{
    /// <summary>N22/N23/N29: "results", "dividend-ex", "dividend-pay" or "macro" as the imported file declares it; empty = general.</summary>
    public string? Category { get; init; }
    /// <summary>Unit of the figures (%, EUR, index points) and the reference period (for example 2026-Q3), as the source states them.</summary>
    public string? Unit { get; init; }
    public string? Period { get; init; }
    /// <summary>The earlier value when the source revised it.</summary>
    public string? Revised { get; init; }
}

public static class EconomicCalendar
{
    public static IReadOnlyList<EconomicEvent> Upcoming(IEnumerable<EconomicEvent> entries,
        DateTimeOffset now, int days = 14) =>
        entries.Where(x=>x.StartsAt >= now && x.StartsAt <= now.AddDays(Math.Clamp(days,1,90)))
        .Where(x=>!string.IsNullOrWhiteSpace(x.Title)&&x.Impact is >=0 and <=3)
        .OrderBy(x=>x.StartsAt).ThenByDescending(x=>x.Impact).Take(300).ToArray();

    /// <summary>Filter the existing economic calendar, before its display limit.
    /// Past entries are available only when explicitly requested.</summary>
    public static IReadOnlyList<EconomicEvent> Select(IEnumerable<EconomicEvent> entries,
        DateTimeOffset now, int days, int minimumImpact, string? country, bool past = false, string? category = null)
    {
        var range = TimeSpan.FromDays(Math.Clamp(days, 1, 90));
        var region = (country ?? "").Trim();
        return entries.Where(IsValid)
            .Where(x => past ? x.StartsAt < now && x.StartsAt >= now - range
                : x.StartsAt >= now && x.StartsAt <= now + range)
            .Where(x => string.IsNullOrWhiteSpace(category) || string.Equals(x.Category?.Trim(), category.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(x => x.Impact >= Math.Clamp(minimumImpact, 0, 3) &&
                (region.Length == 0 || string.Equals(x.Country.Trim(), region, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(x => past ? -x.StartsAt.UtcTicks : x.StartsAt.UtcTicks)
            .ThenByDescending(x => x.Impact).Take(300).ToArray();
    }

    /// <summary>Headline similarity only, not causality or verified coverage.</summary>
    public static IReadOnlyList<NewsItem> RelatedNews(EconomicEvent entry, IEnumerable<NewsItem> news)
    {
        var words = HeadlineDedup.Words(entry.Title);
        return news.Where(x => x.Kind == NewsItemKind.News &&
            Math.Abs((x.PublishedAt - entry.StartsAt).TotalDays) <= 7)
            .OrderByDescending(x => x.PublishedAt).Take(600)
            .Where(x => HeadlineDedup.AreSameStory(words, HeadlineDedup.Words(x.Title)))
            .Take(20).ToArray();
    }

    /// <summary>Import fixed JSON data from a trusted file; no network or embedded scripts.</summary>
    public static IReadOnlyList<EconomicEvent> ImportJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > 1_000_000) throw new InvalidDataException("Calendar exceeds 1 MB.");
        // JSON may contain null objects/fields even when the C# record declares non-nullable strings.
        // Ignore malformed entries rather than allowing a single untrusted entry to abort the import.
        var data = JsonSerializer.Deserialize<List<EconomicEvent?>>(json,
            new JsonSerializerOptions { MaxDepth = 32 }) ?? new();
        if (data.Count > 2000) throw new InvalidDataException("Too many events.");
        return data.Where(IsValid).Select(x => x!).ToArray();
    }

    /// <summary>Import bounded non-recurring timed VEVENT entries; no network or executable content.</summary>
    public static IReadOnlyList<EconomicEvent> ImportIcs(string ics, string source = "iCalendar import", string country = "—")
    {
        ArgumentNullException.ThrowIfNull(ics);
        if (ics.Length > 1_000_000) throw new InvalidDataException("Calendar exceeds 1 MB.");
        var lines = new List<string>();
        foreach (var line in ics.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (line.Length > 0 && (line[0] is ' ' or '\t') && lines.Count > 0)
                lines[^1] += line[1..];
            else lines.Add(line);
            if (lines[^1].Length > 16384) throw new InvalidDataException("Calendar line exceeds limit.");
        }
        var result = new Dictionary<string, EconomicEvent>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        Dictionary<string, (string Header, string Value)>? fields = null;
        var seen = 0;
        var calendar = false;
        foreach (var line in lines)
        {
            var colon = line.IndexOf(':');
            if (colon < 1) continue;
            var header = line[..colon];
            var name = header.Split(';')[0].ToUpperInvariant();
            var value = line[(colon + 1)..];
            if (name == "BEGIN")
            {
                var component = value.ToUpperInvariant();
                if (stack.Count == 0 && component == "VCALENDAR") calendar = true;
                if (stack.Count == 1 && stack.Peek() == "VCALENDAR" && component == "VEVENT")
                {
                    if (++seen > 2000) throw new InvalidDataException("Too many events.");
                    fields = new(StringComparer.OrdinalIgnoreCase);
                }
                stack.Push(component);
                if (stack.Count > 16) throw new InvalidDataException("Calendar nesting exceeds limit.");
                continue;
            }
            if (name == "END")
            {
                if (stack.Count == 0 || !string.Equals(stack.Pop(), value, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Malformed calendar component.");
                if (stack.Count == 1 && fields is not null && value.Equals("VEVENT", StringComparison.OrdinalIgnoreCase))
                {
                    var item = ParseIcsEvent(fields, source, country);
                    if (item is not null && IsValid(item)) result[item.Id] = item;
                    fields = null;
                }
                continue;
            }
            if (fields is not null && stack.Count == 2 && stack.Peek() == "VEVENT")
                fields.TryAdd(name, (header, value));
        }
        if (!calendar || stack.Count != 0) throw new InvalidDataException("Malformed calendar.");
        return result.Values.OrderBy(e => e.StartsAt).ToArray();
    }

    private static EconomicEvent? ParseIcsEvent(Dictionary<string, (string Header, string Value)> fields,
        string source, string country)
    {
        string Get(string name) => fields.TryGetValue(name, out var field) ? field.Value : "";
        if (fields.ContainsKey("RRULE") || fields.ContainsKey("RDATE") || fields.ContainsKey("RECURRENCE-ID") ||
            Get("STATUS").Equals("CANCELLED", StringComparison.OrdinalIgnoreCase)) return null;
        var uid = Get("UID");
        var title = UnescapeIcs(Get("SUMMARY")).Trim();
        if (string.IsNullOrWhiteSpace(uid) || uid.Length > 1024 || title.Length is 0 or > 300 ||
            !fields.TryGetValue("DTSTART", out var start) || !TryIcsTime(start.Header, start.Value, out var at))
            return null;
        var id = "ics-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            Encoding.UTF8.GetBytes(uid))).ToLowerInvariant();
        var url = Get("URL");
        return new EconomicEvent(id, title, country, at, source,
            NetGuard.IsPublicHttpUrl(url) ? url : null) { Category = "macro" };
    }

    private static string UnescapeIcs(string value)
    {
        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '\\' && i + 1 < value.Length)
            {
                c = value[++i];
                if (c is 'n' or 'N') c = ' ';
            }
            sb.Append(char.IsControl(c) ? ' ' : c);
        }
        return sb.ToString();
    }

    private static bool TryIcsTime(string header, string value, out DateTimeOffset at)
    {
        at = default;
        if (value.EndsWith("Z", StringComparison.OrdinalIgnoreCase))
            return DateTimeOffset.TryParseExact(value, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out at);
        var zoneId = header.Split(';').Skip(1).FirstOrDefault(p => p.StartsWith("TZID=", StringComparison.OrdinalIgnoreCase));
        if (zoneId is null || !DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var wall)) return false;
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId[5..].Trim('"'));
            if (zone.IsInvalidTime(wall) || zone.IsAmbiguousTime(wall)) return false;
            at = new DateTimeOffset(wall, zone.GetUtcOffset(wall)).ToUniversalTime();
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        { return false; }
    }

    private static bool IsValid(EconomicEvent? entry) =>
        entry is not null &&
        !string.IsNullOrWhiteSpace(entry.Id) && entry.Id.Length <= 100 &&
        !string.IsNullOrWhiteSpace(entry.Title) && entry.Title.Length <= 300 &&
        !string.IsNullOrWhiteSpace(entry.Country) && entry.Country.Length <= 100 &&
        !string.IsNullOrWhiteSpace(entry.Source) && entry.Source.Length <= 300 &&
        entry.Impact is >= 0 and <= 3;

    /// <summary>RFC 5545 3.1: content lines are folded at 75 octets (CRLF + one space); a UTF-8 character is never split.</summary>
    public static string Fold(string line)
    {
        var sb = new StringBuilder();
        var octets = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            var n = rune.Utf8SequenceLength;
            if (octets + n > 75) { sb.Append("\r\n "); octets = 1; }
            sb.Append(rune.ToString());
            octets += n;
        }
        return sb.ToString();
    }

    public static string ExportIcs(IEnumerable<EconomicEvent> entries)
    {
        static string Clean(string s)=>s.Replace("\\","\\\\").Replace(";","\\;")
            .Replace(",","\\,").Replace("\r"," ").Replace("\n","\\n");
        var sb=new StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Opsis//Crawler//EN\r\nCALSCALE:GREGORIAN\r\n");
        foreach(var x in entries.Where(IsValid).Take(1000))
        {
            var id=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                Encoding.UTF8.GetBytes(x.Id)))[..20].ToLowerInvariant();
            sb.Append("BEGIN:VEVENT\r\nUID:").Append(id).Append("@opsis.local\r\nDTSTAMP:")
                .Append(DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'",CultureInfo.InvariantCulture))
                .Append("\r\nDTSTART:").Append(x.StartsAt.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'",CultureInfo.InvariantCulture))
                .Append("\r\n").Append(Fold("SUMMARY:" + Clean(x.Title)))
                .Append("\r\n").Append(Fold("DESCRIPTION:" + Clean(x.Source))).Append("\r\nEND:VEVENT\r\n");
        }
        return sb.Append("END:VCALENDAR\r\n").ToString();
    }
}
