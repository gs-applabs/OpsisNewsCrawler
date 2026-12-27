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
    /// <summary>A published calendar date with no verified release time. StartsAt is only a UTC date anchor.</summary>
    public DateOnly? ScheduledDate { get; init; }
    /// <summary>iCalendar SEQUENCE when the source states one; null when it does not.</summary>
    public int? Sequence { get; init; }
}

public sealed record EconomicScheduleUpdate(IReadOnlyList<EconomicEvent> Events, IReadOnlySet<string> CancelledIds)
{
    /// <summary>The explicit SEQUENCE of a cancellation; ids whose cancellation states none are absent.</summary>
    public IReadOnlyDictionary<string, int> CancelledRevisions { get; init; } =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Explicit cancellation watermark. Missing iCalendar SEQUENCE means zero.
/// Retain the watermark even after a later reinstatement, so a replay cannot resurrect an older revision.</summary>
public sealed record EconomicCancellation(string Id, int Revision);
public sealed record EconomicCalendarState(List<EconomicEvent> Events, List<EconomicCancellation> Cancellations);

/// <summary>Published monthly observation, not a calendar release date or forecast.</summary>
public sealed record EconomicObservation(string SeriesId, DateOnly Month, decimal Value, string Unit, string Footnote)
{
    public string SourceUrl => SeriesId switch
    {
        EconomicCalendar.EurostatInflationSeries => "https://ec.europa.eu/eurostat/databrowser/view/prc_hicp_minr/default/table?lang=en",
        EconomicCalendar.EurostatUnemploymentSeries => "https://ec.europa.eu/eurostat/databrowser/view/une_rt_m/default/table?lang=en",
        _ => "https://data.bls.gov/timeseries/" + SeriesId
    };
}

public static partial class EconomicCalendar
{
    /// <summary>A provider refusing access must not be probed again by the current view session.</summary>
    public static bool IsAccessRefused(System.Net.HttpStatusCode? status) =>
        status is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests;

    /// <summary>One homogeneous monthly series, ordered by observation month. Missing months stay missing.</summary>
    public static IReadOnlyList<EconomicObservation> ObservationSeries(IEnumerable<EconomicObservation> observations, string seriesId)
    {
        if (seriesId is not (BlsCpiSeries or BlsUnemploymentSeries or EurostatInflationSeries or EurostatUnemploymentSeries))
            return Array.Empty<EconomicObservation>();
        var unit = seriesId == BlsCpiSeries ? "index (1982–84=100)" : "%";
        return observations.Where(o => o.SeriesId == seriesId && o.Unit == unit && o.Month.Day == 1)
            .GroupBy(o => o.Month).Select(g => g.Last()).OrderByDescending(o => o.Month).Take(36).OrderBy(o => o.Month).ToArray();
    }

    /// <summary>Never connect two observations across a missing reference month.</summary>
    public static bool AdjacentObservationMonths(DateOnly a, DateOnly b) =>
        (b.Year - a.Year) * 12 + b.Month - a.Month == 1;

    public const string BlsScheduleUrl = "https://www.bls.gov/schedule/news_release/bls.ics";
    public const string EurostatScheduleUrl = "https://ec.europa.eu/eurostat/o/calendars/eventsIcal?theme=0&category=2";
    public const string BlsDataUrl = "https://api.bls.gov/publicAPI/v1/timeseries/data/";
    public const string BlsCpiSeries = "CUUR0000SA0"; // CPI-U all items, US city average, not seasonally adjusted
    public const string BlsUnemploymentSeries = "LNS14000000"; // civilian unemployment rate, seasonally adjusted

    public const string EurostatInflationSeries = "EU27_2020-HICP-RCH_A";
    public const string EurostatUnemploymentSeries = "EU27_2020-UNEMP-SA";
    public const string EurostatInflationUrl = "https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/prc_hicp_minr?lang=en&freq=M&geo=EU27_2020&unit=RCH_A&coicop18=TOTAL&lastTimePeriod=36";
    public const string EurostatUnemploymentUrl = "https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/une_rt_m?lang=en&freq=M&geo=EU27_2020&s_adj=SA&age=TOTAL&sex=T&unit=PC_ACT&lastTimePeriod=36";

    // Shared bounded HTTP policy for explicit economic data requests.
    private static HttpClient CreateDataClient(HttpMessageHandler? handler)
    {
        var http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(20),
            MaxResponseContentBufferSize = 1_000_000
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("OpsisNewsCrawler/0.31.0");
        return http;
    }

    /// <summary>Request two public BLS series in one explicitly initiated request; no keys, polling or persisted data.</summary>
    public static async Task<IReadOnlyList<EconomicObservation>> FetchBlsObservationsAsync(
        CancellationToken ct = default, HttpMessageHandler? handler = null)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var http = CreateDataClient(handler);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        using var body = new StringContent(JsonSerializer.Serialize(new { seriesid = new[] { BlsCpiSeries, BlsUnemploymentSeries } }), Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, BlsDataUrl) { Content = body };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await DownloadPolicy.ReadLimitedBytesAsync(response.Content, 1_000_000, deadline.Token).ConfigureAwait(false)
            ?? throw new InvalidDataException("BLS response exceeds 1 MB.");
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 24 });
        var root = document.RootElement;
        static string Read(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? "" : "";
        if (Read(root, "status") != "REQUEST_SUCCEEDED" || !root.TryGetProperty("Results", out var results))
            throw new InvalidDataException("BLS did not return successful series data.");
        IEnumerable<JsonElement> groups = results.ValueKind == JsonValueKind.Array ? results.EnumerateArray().ToArray() : new[] { results };
        var observations = new Dictionary<(string, DateOnly), EconomicObservation>();
        foreach (var group in groups.Take(4))
        {
            if (group.ValueKind != JsonValueKind.Object || !group.TryGetProperty("series", out var series) || series.ValueKind != JsonValueKind.Array) continue;
            foreach (var entry in series.EnumerateArray().Take(8))
            {
                var id = Read(entry, "seriesID");
                var unit = id switch { BlsCpiSeries => "index (1982–84=100)", BlsUnemploymentSeries => "%", _ => null };
                if (unit is null || !entry.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) continue;
                foreach (var row in data.EnumerateArray().Take(120))
                {
                    var year = Read(row, "year");
                    var period = Read(row, "period");
                    if (year.Length != 4 || period.Length != 3 || period[0] != 'M' ||
                        !DateOnly.TryParseExact(year + "-" + period[1..] + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) ||
                        !decimal.TryParse(Read(row, "value"), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ||
                        value < 0 || (id == BlsUnemploymentSeries && value > 100)) continue;
                    var footnote = row.TryGetProperty("footnotes", out var notes) && notes.ValueKind == JsonValueKind.Array
                        ? string.Join("; ", notes.EnumerateArray().Take(8).Select(n => Read(n, "text")).Where(n => n.Length > 0)) : "";
                    if (footnote.Length > 300) footnote = footnote[..300];
                    var observation=new EconomicObservation(id,month,value,unit,footnote);
                    if(observations.TryGetValue((id,month),out var prior))
                    {
                        if(prior!=observation)throw new InvalidDataException("BLS response contains conflicting observations.");
                    }
                    else observations.Add((id,month),observation);
                }
            }
        }
        ct.ThrowIfCancellationRequested();
        if (!observations.Values.Any(o => o.SeriesId == BlsCpiSeries) || !observations.Values.Any(o => o.SeriesId == BlsUnemploymentSeries))
            throw new InvalidDataException("BLS response is missing one or both requested series.");
        return observations.Values.GroupBy(o => o.SeriesId).OrderBy(g => g.Key, StringComparer.Ordinal)
            .SelectMany(g => g.OrderByDescending(o => o.Month).Take(36)).ToArray();
    }

    /// <summary>Two fixed, narrowly filtered Eurostat series; no arbitrary dataset requests or periodic polling.</summary>
    public static async Task<IReadOnlyList<EconomicObservation>> FetchEurostatObservationsAsync(
        CancellationToken ct = default, HttpMessageHandler? handler = null)
    {
        using var http = CreateDataClient(handler);
        http.Timeout = Timeout.InfiniteTimeSpan; // the linked per-series deadline also bounds body reads
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        async Task<IReadOnlyList<EconomicObservation>> Fetch(string url, string id)
        {
            ct.ThrowIfCancellationRequested();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                var bytes = await DownloadPolicy.ReadLimitedBytesAsync(response.Content, 1_000_000, deadline.Token).ConfigureAwait(false)
                    ?? throw new InvalidDataException("Eurostat response exceeds 1 MB.");
                using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 24 });
                return ParseEurostatObservations(document.RootElement, id);
            }
            catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
            {
                throw new HttpRequestException($"Eurostat series {id} exceeded its 30-second deadline.", ex);
            }
        }
        var inflation = await Fetch(EurostatInflationUrl, EurostatInflationSeries).ConfigureAwait(false);
        var unemployment = await Fetch(EurostatUnemploymentUrl, EurostatUnemploymentSeries).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return inflation.Concat(unemployment).ToArray();
    }

    private static IReadOnlyList<EconomicObservation> ParseEurostatObservations(JsonElement root, string id)
    {
        // JSON-stat positions are flat offsets, not chronological object enumeration order.
        // Our query fixes every dimension except time; reject unexpected dimensions instead of mixing series.
        InvalidDataException Invalid() => new("Unexpected Eurostat series dimensions or missing monthly observations.");
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("id", out var ids) || ids.ValueKind != JsonValueKind.Array ||
            !root.TryGetProperty("size", out var sizes) || sizes.ValueKind != JsonValueKind.Array ||
            !root.TryGetProperty("dimension", out var dimensions) || dimensions.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("value", out var values) || ids.GetArrayLength() != sizes.GetArrayLength() ||
            ids.GetArrayLength() is < 2 or > 12) throw Invalid();
        var expected = id == EurostatInflationSeries
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["freq"]="M", ["geo"]="EU27_2020", ["unit"]="RCH_A", ["coicop18"]="TOTAL" }
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["freq"]="M", ["geo"]="EU27_2020", ["unit"]="PC_ACT", ["s_adj"]="SA", ["age"]="TOTAL", ["sex"]="T" };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var months = new Dictionary<int, DateOnly>();
        var timeSize = 0;
        for (var i = 0; i < ids.GetArrayLength(); i++)
        {
            if (ids[i].ValueKind != JsonValueKind.String || sizes[i].ValueKind != JsonValueKind.Number || !sizes[i].TryGetInt32(out var count))
                throw Invalid();
            var name = ids[i].GetString()!;
            if (!seen.Add(name) || !dimensions.TryGetProperty(name, out var dim) || dim.ValueKind != JsonValueKind.Object ||
                !dim.TryGetProperty("category", out var category) || category.ValueKind != JsonValueKind.Object ||
                !category.TryGetProperty("index", out var index) || index.ValueKind != JsonValueKind.Object) throw Invalid();
            if (name.Equals("time", StringComparison.OrdinalIgnoreCase))
            {
                if (count is < 1 or > 36) throw Invalid();
                timeSize = count;
                foreach (var item in index.EnumerateObject())
                {
                    if (item.Value.ValueKind != JsonValueKind.Number || !item.Value.TryGetInt32(out var position) ||
                        position < 0 || position >= count ||
                        !DateOnly.TryParseExact(item.Name + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) ||
                        !months.TryAdd(position, month)) throw Invalid();
                }
                if (months.Count != count || months.Values.Distinct().Count() != count) throw Invalid();
            }
            else if (!expected.TryGetValue(name, out var code) || count != 1 ||
                     index.EnumerateObject().Count() != 1 || !index.TryGetProperty(code, out var position) ||
                     position.ValueKind != JsonValueKind.Number || !position.TryGetInt32(out var zero) || zero != 0) throw Invalid();
        }
        if (timeSize == 0 || !expected.Keys.All(seen.Contains)) throw Invalid();
        static JsonElement Cell(JsonElement cells, int position)
        {
            if (cells.ValueKind == JsonValueKind.Array && position < cells.GetArrayLength()) return cells[position];
            if (cells.ValueKind == JsonValueKind.Object && cells.TryGetProperty(position.ToString(CultureInfo.InvariantCulture), out var value)) return value;
            return default;
        }
        root.TryGetProperty("status", out var status);
        var result = new List<EconomicObservation>();
        foreach (var (position, month) in months)
        {
            var cell = Cell(values, position);
            if (cell.ValueKind != JsonValueKind.Number || !cell.TryGetDecimal(out var number) ||
                (id == EurostatUnemploymentSeries && (number < 0 || number > 100))) continue;
            var flag = Cell(status, position);
            var note = flag.ValueKind == JsonValueKind.String ? flag.GetString() ?? "" : "";
            if (note.Length > 80) note = note[..80];
            result.Add(new EconomicObservation(id, month, number, "%", note));
        }
        if (result.Count == 0) throw Invalid();
        return result.OrderByDescending(o => o.Month).ToArray();
    }

    /// <summary>Fetch the official BLS publication schedule on explicit request. No background polling.
    /// A failed or empty response is never applied to the user's existing calendar.</summary>
    public static async Task<IReadOnlyList<EconomicEvent>> FetchBlsScheduleAsync(CancellationToken ct = default, HttpMessageHandler? handler = null) =>
        (await FetchUpdateAsync(false, ct, handler).ConfigureAwait(false)).Events;

    public static async Task<IReadOnlyList<EconomicEvent>> FetchEurostatScheduleAsync(CancellationToken ct = default, HttpMessageHandler? handler = null) =>
        (await FetchUpdateAsync(true, ct, handler).ConfigureAwait(false)).Events;

    public static Task<EconomicScheduleUpdate> FetchUpdateAsync(bool eurostat, CancellationToken ct = default, HttpMessageHandler? handler = null) =>
        eurostat
            ? FetchScheduleAsync(EurostatScheduleUrl, "Eurostat", "EU", "eurostat-", true, ct, handler)
            : FetchScheduleAsync(BlsScheduleUrl, "U.S. Bureau of Labor Statistics (BLS)", "US", "bls-", false, ct, handler);

    private static async Task<EconomicScheduleUpdate> FetchScheduleAsync(string url, string source, string country,
        string prefix, bool dateOnly, CancellationToken ct, HttpMessageHandler? handler)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var http = CreateDataClient(handler);
        // Standard content negotiation: some calendar downloads are served as files or plain text.
        // Never retry access denials, impersonate browsers or bypass provider controls.
        http.DefaultRequestHeaders.Accept.ParseAdd("text/calendar, application/octet-stream;q=0.9, text/plain;q=0.8, */*;q=0.1");
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await DownloadPolicy.ReadLimitedBytesAsync(response.Content, 1_000_000, deadline.Token).ConfigureAwait(false)
            ?? throw new InvalidDataException("Calendar exceeds 1 MB.");
        using var reader = new StreamReader(new MemoryStream(bytes, writable: false));
        // BLS explicitly publishes in Eastern Time; Eurostat explicitly publishes in Luxembourg time.
        // Only these fixed provider requests may supply a default for a floating DTSTART.
        var body = reader.ReadToEnd();
        var update = ParseIcs(body, source, country, dateOnly,
            country == "US" ? "America/New_York" : "Europe/Luxembourg", requireEvents: true);
        var entries = update.Events.Select(e => e with { Id = prefix + e.Id, Url = url }).ToArray();
        var cancelled = update.CancelledIds.Select(id => prefix + id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (entries.Length == 0 && cancelled.Count == 0) throw new InvalidDataException("No supported scheduled events returned.");
        ct.ThrowIfCancellationRequested();
        return new EconomicScheduleUpdate(entries, cancelled)
        {
            CancelledRevisions = update.CancelledRevisions.ToDictionary(r => prefix + r.Key, r => r.Value, StringComparer.OrdinalIgnoreCase)
        };
    }

    public const int StoredEventLimit = 1000;

    /// <summary>Stable-ID update; under capacity pressure preserve near-term releases and recent history,
    /// not arbitrarily distant dates. The optional clock is for deterministic tests.</summary>
    public static List<EconomicEvent> Merge(IEnumerable<EconomicEvent> existing, IEnumerable<EconomicEvent> incoming,
        DateTimeOffset? now = null)
    {
        var unique = existing.Concat(incoming).Where(IsValid).GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Aggregate((kept, next) => IsOlderRevision(next.Sequence, kept.Sequence) ? kept : next)).ToList();
        if (unique.Count > StoredEventLimit)
        {
            var clock = now ?? DateTimeOffset.Now;
            var localDay = DateOnly.FromDateTime(clock.DateTime);
            var utcDay = DateOnly.FromDateTime(clock.UtcDateTime);
            int Distance(EconomicEvent e) => e.ScheduledDate is { } day
                ? day.DayNumber - localDay.DayNumber
                : DateOnly.FromDateTime(e.StartsAt.UtcDateTime).DayNumber - utcDay.DayNumber;
            // Keep the entire forward 90-day display window first when possible, then
            // the recent 90-day history. Beyond those windows prefer nearer dates.
            static int Priority(int distance) => distance is >= 0 and <= 90 ? 0
                : distance is >= -90 and < 0 ? 1 : 2;
            unique = unique.Select(e => (Event: e, Distance: Distance(e)))
                .OrderBy(x => Priority(x.Distance)).ThenBy(x => Math.Abs(x.Distance))
                .ThenByDescending(x => x.Distance >= 0)
                .ThenByDescending(x => x.Event.Impact)
                .ThenBy(x => x.Event.Id, StringComparer.OrdinalIgnoreCase)
                .Take(StoredEventLimit).Select(x => x.Event).ToList();
        }
        // Preserve the established chronological storage format and deterministic ID tie-break.
        return unique.OrderBy(x => x.StartsAt).ThenBy(x => x.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Apply explicit provider cancellations only; never infer cancellation from an absent entry.</summary>
    public static List<EconomicEvent> ApplyUpdate(IEnumerable<EconomicEvent> existing, EconomicScheduleUpdate update)
    {
        // A cancellation that states an older revision than the saved event does not remove it.
        var retained = existing.Where(IsValid).Where(e => !update.CancelledIds.Contains(e.Id) ||
            IsOlderRevision(update.CancelledRevisions.TryGetValue(e.Id, out var cancelledAt) ? cancelledAt : null, e.Sequence)).ToList();
        var byId = retained.GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);
        var incoming = update.Events.Where(IsValid).Where(e => !update.CancelledIds.Contains(e.Id)).Select(e =>
        {
            // A schedule does not carry release figures. Preserve explicitly imported enrichment
            // only when the identity, source, title and release time still describe the same event.
            if (!byId.TryGetValue(e.Id, out var old) || IsOlderRevision(e.Sequence, old.Sequence) ||
                !string.Equals(old.Source, e.Source, StringComparison.Ordinal) ||
                !string.Equals(old.Country, e.Country, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(old.Title, e.Title, StringComparison.Ordinal) ||
                old.StartsAt != e.StartsAt || old.ScheduledDate != e.ScheduledDate ||
                (e.Period is not null && old.Period != e.Period) ||
                (e.Unit is not null && old.Unit != e.Unit)) return e;
            return e with
            {
                Actual = e.Actual ?? old.Actual, Forecast = e.Forecast ?? old.Forecast,
                Previous = e.Previous ?? old.Previous, Unit = e.Unit ?? old.Unit,
                Period = e.Period ?? old.Period, Revised = e.Revised ?? old.Revised
            };
        });
        return Merge(retained, incoming);
    }

    public const int StoredCancellationLimit = 4000;

    public static List<EconomicCancellation> CleanCancellations(IEnumerable<EconomicCancellation>? entries)
    {
        return (entries??Array.Empty<EconomicCancellation>())
            .Where(x=>x is not null&&!string.IsNullOrWhiteSpace(x.Id)&&x.Id.Length<=100&&x.Revision>=0)
            .GroupBy(x=>x.Id,StringComparer.OrdinalIgnoreCase)
            .Select(g=>g.OrderByDescending(x=>x.Revision).First())
            .OrderBy(x=>x.Id,StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Use the same calendar owner and config transaction. A missing event
    /// does not imply cancellation; an explicit cancellation blocks every older
    /// or equal sequence, including an unversioned replay. A strictly higher
    /// stated sequence may reinstate the event. Never silently evict watermarks.</summary>
    public static EconomicCalendarState ApplyPersistentUpdate(IEnumerable<EconomicEvent> existing,
        IEnumerable<EconomicCancellation>? cancellations, EconomicScheduleUpdate update)
    {
        var markers=CleanCancellations(cancellations).ToDictionary(x=>x.Id,StringComparer.OrdinalIgnoreCase);
        foreach(var id in update.CancelledIds)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100)continue;
            int revision=update.CancelledRevisions.TryGetValue(id,out var stated)?stated:0;
            if(revision<0)continue;
            if(!markers.TryGetValue(id,out var old)||revision>old.Revision)
                markers[id]=new EconomicCancellation(id,revision);
        }
        if(markers.Count>StoredCancellationLimit)
            throw new InvalidDataException("Calendar cancellation capacity exceeded; existing calendar retained.");
        bool Allowed(EconomicEvent e)=>IsValid(e)&&
            (!markers.TryGetValue(e.Id,out var marker)||(e.Sequence??0)>marker.Revision);
        var retained=existing.Where(Allowed).ToArray();
        var incoming=update.Events.Where(Allowed).ToArray();
        // Keep the existing enrichment and stable-ID merge; cancellations have
        // already been applied through their persistent revision watermarks.
        var events=ApplyUpdate(retained,new EconomicScheduleUpdate(incoming,new HashSet<string>(StringComparer.OrdinalIgnoreCase)));
        return new EconomicCalendarState(events,markers.Values.OrderBy(x=>x.Id,StringComparer.OrdinalIgnoreCase).ToList());
    }

    public static EconomicScheduleUpdate FromEvents(IEnumerable<EconomicEvent> entries)=>
        new(entries.ToArray(),new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    /// <summary>Full backups carry both the events and the cancellation watermarks.
    /// Filtered event exports keep the established array format.</summary>
    public static string ExportBackup(IEnumerable<EconomicEvent> entries,IEnumerable<EconomicCancellation> cancellations)
    {
        var state=ApplyPersistentUpdate(Array.Empty<EconomicEvent>(),cancellations,FromEvents(entries));
        var json=JsonSerializer.Serialize(state,new JsonSerializerOptions{WriteIndented=true});
        if(Encoding.UTF8.GetByteCount(json)>1_000_000)throw new InvalidDataException("Calendar exceeds 1 MB.");
        return json;
    }

    public static EconomicScheduleUpdate ImportBackupOrEvents(string json)
    {
        if(Encoding.UTF8.GetByteCount(json)>1_000_000)throw new InvalidDataException("Calendar exceeds 1 MB.");
        using var document=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=32});
        if(document.RootElement.ValueKind==JsonValueKind.Array)return FromEvents(ImportJson(json));
        if(document.RootElement.ValueKind!=JsonValueKind.Object||
            !document.RootElement.TryGetProperty(nameof(EconomicCalendarState.Events),out var eventNode)||
            !document.RootElement.TryGetProperty(nameof(EconomicCalendarState.Cancellations),out var cancelNode)||
            eventNode.ValueKind!=JsonValueKind.Array||cancelNode.ValueKind!=JsonValueKind.Array)
            throw new InvalidDataException("Invalid calendar backup.");
        if(eventNode.GetArrayLength()>2000||cancelNode.GetArrayLength()>StoredCancellationLimit)
            throw new InvalidDataException("Calendar backup exceeds item limit.");
        var events=ImportJson(eventNode.GetRawText());
        var cancellations=CleanCancellations(cancelNode.Deserialize<List<EconomicCancellation>>(
            new JsonSerializerOptions{MaxDepth=32}));
        return new EconomicScheduleUpdate(events,cancellations.Select(x=>x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase))
        {
            CancelledRevisions=cancellations.ToDictionary(x=>x.Id,x=>x.Revision,StringComparer.OrdinalIgnoreCase)
        };
    }

    /// <summary>Only two stated revisions can be compared; without one the newest received copy applies.</summary>
    private static bool IsOlderRevision(int? candidate, int? saved) => candidate is { } c && saved is { } s && c < s;

    public static IReadOnlyList<EconomicEvent> Upcoming(IEnumerable<EconomicEvent> entries,
        DateTimeOffset now, int days = 14) =>
        Select(entries, now, days, 0, null);

    /// <summary>Filter the existing economic calendar, before its display limit.
    /// Past entries are available only when explicitly requested.</summary>
    public static IReadOnlyList<EconomicEvent> Select(IEnumerable<EconomicEvent> entries,
        DateTimeOffset now, int days, int minimumImpact, string? country, bool past = false, string? category = null)
    {
        var range = TimeSpan.FromDays(Math.Clamp(days, 1, 90));
        var region = (country ?? "").Trim();
        return entries.Where(IsValid)
            .Where(x => x.ScheduledDate is { } date
                ? (past ? date < DateOnly.FromDateTime(now.Date) && date >= DateOnly.FromDateTime((now - range).Date)
                        : date >= DateOnly.FromDateTime(now.Date) && date <= DateOnly.FromDateTime((now + range).Date))
                : (past ? x.StartsAt < now && x.StartsAt >= now - range : x.StartsAt >= now && x.StartsAt <= now + range))
            .Where(x => string.IsNullOrWhiteSpace(category) || string.Equals(x.Category?.Trim(), category.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(x => x.Impact >= Math.Clamp(minimumImpact, 0, 3) &&
                (region.Length == 0 || string.Equals(x.Country.Trim(), region, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(x => past ? -x.StartsAt.UtcTicks : x.StartsAt.UtcTicks)
            .ThenByDescending(x => x.Impact).Take(300).ToArray();
    }

    /// <summary>Stored calendar entries whose own date falls inside an inclusive period, oldest first. Event-linked context
    /// for a price comparison: only what the local calendar already holds (a published date or a UTC anchor), nothing inferred.</summary>
    public static IReadOnlyList<EconomicEvent> InPeriod(IEnumerable<EconomicEvent> entries, DateOnly from, DateOnly to, int max = 12)
    {
        if (to < from) return Array.Empty<EconomicEvent>();
        static DateOnly Day(EconomicEvent e) => e.ScheduledDate ?? DateOnly.FromDateTime(e.StartsAt.UtcDateTime);
        return entries.Where(IsValid).Where(e => Day(e) >= from && Day(e) <= to)
            .OrderBy(e => Day(e)).ThenByDescending(e => e.Impact).ThenBy(e => e.Id, StringComparer.Ordinal)
            .Take(Math.Clamp(max, 1, 50)).ToArray();
    }

    public static string DisplayDate(EconomicEvent entry, bool greek) =>
        entry.ScheduledDate is { } date
            ? date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + (greek ? " · Ώρα άγνωστη" : " · Time unknown")
            : entry.StartsAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Actual minus forecast and actual minus previous, in the explicitly declared unit.
    /// Only unambiguous invariant numeric fields are accepted; no inferred units, magnitude or sentiment.</summary>
    public static (decimal? ForecastDelta, decimal? PreviousDelta) ReleaseDeltas(EconomicEvent entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Unit) || entry.Unit.Length > 40) return (null, null);
        const NumberStyles styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        static decimal? Parse(string? text) => text is { Length: > 0 and <= 40 } &&
            decimal.TryParse(text.Trim(), styles, CultureInfo.InvariantCulture, out var value) ? value : null;
        var actual = Parse(entry.Actual);
        if (actual is null) return (null, null);
        decimal? Delta(string? other)
        {
            var value = Parse(other);
            if (value is null) return null;
            try { return actual.Value - value.Value; }
            catch (OverflowException) { return null; }
        }
        return (Delta(entry.Forecast), Delta(entry.Previous));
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

    /// <summary>Round-trip the existing calendar schema including numerical enrichment and provenance.</summary>
    public static string ExportJson(IEnumerable<EconomicEvent> entries)
    {
        var json = JsonSerializer.Serialize(Merge(Array.Empty<EconomicEvent>(), entries),
            new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 1_000_000)
            throw new InvalidDataException("Calendar exceeds 1 MB.");
        return json;
    }

    /// <summary>Import bounded non-recurring timed VEVENT entries; no network or executable content.</summary>
    public static IReadOnlyList<EconomicEvent> ImportIcs(string ics, string source = "iCalendar import", string country = "—", bool allowDateOnly = false) =>
        ParseIcs(ics, source, country, allowDateOnly).Events;

    /// <summary>Classify a local calendar explicitly; never infer corporate or macro status from a headline.</summary>
    public static IReadOnlyList<EconomicEvent> ImportClassifiedIcs(string ics, string source, string country, string category)
        => ImportClassifiedIcsUpdate(ics,source,country,category).Events;

    public static EconomicScheduleUpdate ImportClassifiedIcsUpdate(string ics,string source,string country,string category)
    {
        source = (source ?? "").Trim();
        country = (country ?? "").Trim();
        category = (category ?? "").Trim().ToLowerInvariant();
        if (source.Length is < 1 or > 300 || country.Length is < 1 or > 100 ||
            category is not ("macro" or "results" or "dividend-ex" or "dividend-pay" or "other"))
            throw new InvalidDataException("Invalid calendar import metadata.");
        var update=ParseIcs(ics,source,country,allowDateOnly:true);
        return update with {Events=update.Events.Select(e=>e with{Category=category}).ToArray()};
    }

    private static EconomicScheduleUpdate ParseIcs(string ics, string source, string country, bool allowDateOnly,
        string? defaultZone = null, bool requireEvents = false)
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
        var cancelled = new HashSet<string>(StringComparer.Ordinal);
        // Highest SEQUENCE accepted per UID: an older revision never overrides a newer one, whatever the file order.
        var revisions = new Dictionary<string, int>(StringComparer.Ordinal);
        var cancelledRevisions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var stack = new Stack<string>();
        Dictionary<string, (string Header, string Value)>? fields = null;
        var seen = 0;
        var withUid = 0;
        var withSummary = 0;
        var withStart = 0;
        var recurring = 0;
        var startFormats = new HashSet<string>(StringComparer.Ordinal);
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
                    int? stated = fields.TryGetValue("SEQUENCE", out var revision) &&
                        int.TryParse(revision.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
                    var sequence = stated ?? 0;
                    if (fields.TryGetValue("STATUS", out var status) && status.Value.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase) &&
                        !fields.ContainsKey("RECURRENCE-ID") && fields.TryGetValue("UID", out var uid) &&
                        !string.IsNullOrWhiteSpace(uid.Value) && uid.Value.Length <= 1024)
                    {
                        // At the same revision an explicit cancellation wins.
                        var cancelledId = IcsId(uid.Value);
                        if (!revisions.TryGetValue(cancelledId, out var accepted) || sequence >= accepted)
                        {
                            revisions[cancelledId] = sequence;
                            cancelled.Add(cancelledId);
                            if (stated is { } cancelledAt) cancelledRevisions[cancelledId] = cancelledAt;
                            else cancelledRevisions.Remove(cancelledId);
                        }
                    }
                    if (fields.ContainsKey("UID")) withUid++;
                    if (fields.ContainsKey("SUMMARY")) withSummary++;
                    if (fields.ContainsKey("RRULE") || fields.ContainsKey("RDATE") || fields.ContainsKey("RECURRENCE-ID")) recurring++;
                    if (fields.TryGetValue("DTSTART", out var startField))
                    {
                        withStart++;
                        // Report only shape and safe timezone characters, never titles or arbitrary response content.
                        var shape = new string(startField.Value.Take(32).Select(c => char.IsAsciiDigit(c) ? 'd' : c is 'T' or 'Z' or '+' or '-' or ':' ? c : '?').ToArray());
                        var zone = startField.Header.Split(';').FirstOrDefault(p => p.StartsWith("TZID=", StringComparison.OrdinalIgnoreCase));
                        var safeZone = zone is null ? "none" : new string(zone.Skip(5).Take(80).Where(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '_' or '-' or ' ').ToArray());
                        if (startFormats.Count < 8) startFormats.Add(shape + "/TZID=" + safeZone);
                    }
                    var item = ParseIcsEvent(fields, source, country, allowDateOnly, defaultZone);
                    if (item is not null && IsValid(item) &&
                        (!revisions.TryGetValue(item.Id, out var current) || sequence >= current))
                    {
                        if (sequence > current)
                        {
                            cancelled.Remove(item.Id);
                            cancelledRevisions.Remove(item.Id);
                        }
                        revisions[item.Id] = sequence;
                        result[item.Id] = item with { Sequence = stated };
                    }
                    fields = null;
                }
                continue;
            }
            if (fields is not null && stack.Count == 2 && stack.Peek() == "VEVENT")
                fields.TryAdd(name, (header, value));
        }
        if (!calendar || stack.Count != 0) throw new InvalidDataException("Malformed calendar.");
        var events = result.Values.Where(e => !cancelled.Contains(e.Id)).OrderBy(e => e.StartsAt).ToArray();
        if (requireEvents && events.Length == 0 && cancelled.Count == 0)
            throw new InvalidDataException($"No supported scheduled events returned. VEVENT={seen}; UID={withUid}; SUMMARY={withSummary}; DTSTART={withStart}; recurring={recurring}; formats={string.Join(", ", startFormats)}.");
        return new EconomicScheduleUpdate(events, cancelled) { CancelledRevisions = cancelledRevisions };
    }

    private static EconomicEvent? ParseIcsEvent(Dictionary<string, (string Header, string Value)> fields,
        string source, string country, bool allowDateOnly, string? defaultZone)
    {
        string Get(string name) => fields.TryGetValue(name, out var field) ? field.Value : "";
        if (fields.ContainsKey("RRULE") || fields.ContainsKey("RDATE") || fields.ContainsKey("RECURRENCE-ID") ||
            Get("STATUS").Equals("CANCELLED", StringComparison.OrdinalIgnoreCase)) return null;
        var uid = Get("UID");
        var title = UnescapeIcs(Get("SUMMARY")).Trim();
        if (string.IsNullOrWhiteSpace(uid) || uid.Length > 1024 || title.Length is 0 or > 300 ||
            !fields.TryGetValue("DTSTART", out var start))
            return null;
        DateOnly? scheduledDate = null;
        DateTimeOffset at;
        if (allowDateOnly && DateOnly.TryParseExact(start.Value, "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var day))
        {
            scheduledDate = day;
            at = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        }
        else if (!TryIcsTime(start.Header, start.Value, defaultZone, out at)) return null;
        var id = IcsId(uid);
        var url = Get("URL");
        return new EconomicEvent(id, title, country, at, source,
            NetGuard.IsPublicHttpUrl(url) ? url : null) { Category = "macro", ScheduledDate = scheduledDate };
    }

    private static string IcsId(string uid) => "ics-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        Encoding.UTF8.GetBytes(uid))).ToLowerInvariant();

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

    private static bool TryIcsTime(string header, string value, string? defaultZone, out DateTimeOffset at)
    {
        at = default;
        if (value.EndsWith("Z", StringComparison.OrdinalIgnoreCase))
            return DateTimeOffset.TryParseExact(value, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out at);
        var zoneId = header.Split(';').Skip(1).FirstOrDefault(p => p.StartsWith("TZID=", StringComparison.OrdinalIgnoreCase));
        var zoneName = zoneId is null ? defaultZone : zoneId[5..].Trim('"');
        if (string.IsNullOrWhiteSpace(zoneName) || !DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var wall)) return false;
        // Explicit aliases for the same Eastern US timezone; unknown explicit zones are still rejected.
        if (zoneName.Equals("US/Eastern", StringComparison.OrdinalIgnoreCase) ||
            zoneName.Equals("US-Eastern", StringComparison.OrdinalIgnoreCase) ||
            zoneName.Equals("Eastern Time (US & Canada)", StringComparison.OrdinalIgnoreCase))
            zoneName = "America/New_York";
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneName);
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
        entry.Impact is >= 0 and <= 3 &&
        entry.Sequence is null or >= 0;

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
                .Append(x.ScheduledDate is { } date
                    ? "\r\nDTSTART;VALUE=DATE:" + date.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
                    : "\r\nDTSTART:" + x.StartsAt.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture))
                .Append("\r\n").Append(Fold("SUMMARY:" + Clean(x.Title)))
                .Append("\r\n").Append(Fold("DESCRIPTION:" + Clean(x.Source))) .Append("\r\n");
            if (x.Sequence is { } sequence) sb.Append("SEQUENCE:").Append(sequence.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            if (NetGuard.IsPublicHttpUrl(x.Url)) sb.Append(Fold("URL:" + x.Url)).Append("\r\n");
            sb.Append("END:VEVENT\r\n");
        }
        return sb.Append("END:VCALENDAR\r\n").ToString();
    }
}
