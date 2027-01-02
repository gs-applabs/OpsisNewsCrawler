using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpsisNewsCrawler.Core;

/// <summary>Where the price of an instrument comes from.</summary>
public enum QuoteSource
{
    /// <summary>Euronext Athens official 15-minute delayed trade files (key = ISIN).</summary>
    Athens,
    /// <summary>gold-api.com spot prices: XAU, XAG, XPT, XPD, HG (key = symbol). Free, no API key.</summary>
    Metals,
    /// <summary>Brent, WTI, Henry Hub gas (key = FRED series id): public FRED/EIA daily prices; optional delayed Yahoo futures when enabled.</summary>
    Energy,
    /// <summary>Shares of the other Euronext markets (Market = MIC, key = ISIN): the Euronext "Download" CSV, end-of-day prices.</summary>
    Euronext,
    /// <summary>gold-api.com crypto spot prices: BTC, ETH (key = symbol). Free, no API key, real time.</summary>
    Crypto,
    /// <summary>Frankfurter (ECB reference rates): currency pairs, key = "EURUSD" (base+quote). Once a working day.</summary>
    Currency,
    /// <summary>Yahoo Finance (unofficial, opt-in): any share, index, currency, future or crypto it offers; key = Yahoo symbol. At most one request per instrument every 15 minutes.</summary>
    Yahoo
}

/// <summary>History identity is separate from quote/alert identity. Earlier
/// bare energy and metals keys may contain both spot and futures history.
/// Preserve those files but never implicitly treat them as verified spot.</summary>
public static class QuoteHistoryKeys
{
    private static readonly HashSet<string> LegacyEnergy=new(StringComparer.OrdinalIgnoreCase)
        {"DCOILBRENTEU","DCOILWTICO","DHHNGSP"};
    private static readonly HashSet<string> LegacyMetals=new(StringComparer.OrdinalIgnoreCase)
        {"XAU","XAG","XPT","XPD","HG"};

    public static bool IsSpot(QuoteSource source)=>source is QuoteSource.Energy or QuoteSource.Metals;
    public static string For(QuoteSource source,string? market,string code)=>source switch
    {
        QuoteSource.Energy=>"spot:energy:"+code,
        QuoteSource.Metals=>"spot:metals:"+code,
        QuoteSource.Euronext=>(market??"")+":"+code,
        _=>code
    };
    public static bool IsLegacyAmbiguous(string code)=>LegacyEnergy.Contains(code)||LegacyMetals.Contains(code);
    public static string ResolveLegacySpot(string code)=>LegacyEnergy.Contains(code)?For(QuoteSource.Energy,null,code):
        LegacyMetals.Contains(code)?For(QuoteSource.Metals,null,code):code;
    public static string? FromLedgerKey(string? key)
    {
        var parts=(key??"").Split('|',3);
        if(parts.Length!=3||!Enum.TryParse<QuoteSource>(parts[0],true,out var source)||
            !Enum.IsDefined(source)||string.IsNullOrWhiteSpace(parts[2]))return null;
        return For(source,parts[1],parts[2]);
    }
}

/// <summary>One line of the watch list.</summary>
public sealed class QuoteInstrument
{
    public QuoteSource Source { get; set; }
    /// <summary>ISIN (Athens), spot symbol (Metals) or FRED series id (Energy).</summary>
    public string Code { get; set; } = "";

    /// <summary>Euronext shares: the market's MIC (XATH, XPAR, XAMS, XBRU, XLIS, XMSM, MTAA, XOSL); empty for metals and energy.</summary>
    public string Market { get; set; } = "";
    public string Symbol { get; set; } = "";
    public string NameEl { get; set; } = "";
    public string NameEn { get; set; } = "";
    /// <summary>Currency symbol shown after the price.</summary>
    public string Unit { get; set; } = "€";
    public bool Enabled { get; set; } = true;

    public QuoteInstrument() { }

    public QuoteInstrument(QuoteSource source, string code, string symbol, string nameEl, string nameEn, string unit, bool enabled = true)
    {
        Source = source; Code = code; Symbol = symbol; NameEl = nameEl; NameEn = nameEn; Unit = unit; Enabled = enabled;
    }

    public string DisplayName(bool greek) => greek ? NameEl : NameEn;

    /// <summary>The key under which the prices of this instrument are stored (Euronext shares of other markets: "MIC:ISIN").</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string StoreKey=>QuoteHistoryKeys.For(Source,Market,Code);

    /// <summary>Copies all instrument fields, including the market identifier used by Euronext.</summary>
    public QuoteInstrument Clone() => new(Source, Code, Symbol, NameEl, NameEn, Unit, Enabled) { Market = Market };

    public static List<QuoteInstrument> Defaults() => new()
    {
        // Athens — ISINs checked against the 2026-10-13 trade file and OpenFIGI (see docs/DATA-SOURCES.md).
        new(QuoteSource.Athens, "GRS003003035", "ETE", "Εθνική Τράπεζα", "National Bank", "€") { Market = "XATH" },
        new(QuoteSource.Athens, "GRS829003003", "EUROB", "Eurobank", "Eurobank", "€") { Market = "XATH" },
        new(QuoteSource.Athens, "GRS830003000", "ALPHA", "Alpha Bank", "Alpha Bank", "€") { Market = "XATH" },
        new(QuoteSource.Athens, "GRS831003009", "TPEIR", "Πειραιώς", "Piraeus Bank", "€") { Market = "XATH" },
        new(QuoteSource.Athens, "GRS533003000", "OPTIMA", "Optima Bank", "Optima Bank", "€", enabled: false) { Market = "XATH" },
        new(QuoteSource.Athens, "GRS260333000", "HTO", "ΟΤΕ", "OTE", "€") { Market = "XATH" },
        new(QuoteSource.Athens, "GRS434003000", "PPC", "ΔΕΗ", "PPC", "€") { Market = "XATH" },
        new(QuoteSource.Athens, "GRS298343005", "ELPE", "Helleniq Energy", "Helleniq Energy", "€") { Market = "XATH" },
        new(QuoteSource.Athens, "GRS426003000", "MOH", "Motor Oil", "Motor Oil", "€") { Market = "XATH" },
        new(QuoteSource.Athens, "GRS419003009", "ALWN", "Allwyn (ΟΠΑΠ)", "Allwyn (OPAP)", "€") { Market = "XATH" },
        new(QuoteSource.Athens, "GRS282183003", "BELA", "Jumbo", "Jumbo", "€") { Market = "XATH" },
        new(QuoteSource.Athens, "GRS495003006", "AEGN", "Aegean", "Aegean", "€") { Market = "XATH" },
        new(QuoteSource.Athens, "GRS395363005", "EXAE", "Euronext Athens", "Euronext Athens", "€", enabled: false) { Market = "XATH" },
        // Metals (USD per troy ounce; copper per pound)
        new(QuoteSource.Metals, "XAU", "XAU", "Χρυσός", "Gold", "$/oz"),
        new(QuoteSource.Metals, "XAG", "XAG", "Άργυρος", "Silver", "$/oz"),
        new(QuoteSource.Metals, "XPT", "XPT", "Πλατίνα", "Platinum", "$/oz", enabled: false),
        new(QuoteSource.Metals, "XPD", "XPD", "Παλλάδιο", "Palladium", "$/oz", enabled: false),
        new(QuoteSource.Metals, "HG", "HG", "Χαλκός", "Copper", "$/lb"),
        // Crypto (real time, gold-api.com)
        new(QuoteSource.Crypto, "BTC", "BTC", "Bitcoin", "Bitcoin", "$", enabled: false),
        new(QuoteSource.Crypto, "ETH", "ETH", "Ethereum", "Ethereum", "$", enabled: false),
        // Currencies (ECB reference rates, once a working day)
        new(QuoteSource.Currency, "EURUSD", "EUR/USD", "Ευρώ / Δολάριο ΗΠΑ", "Euro / US dollar", "", enabled: false),
        new(QuoteSource.Currency, "EURGBP", "EUR/GBP", "Ευρώ / Στερλίνα", "Euro / British pound", "", enabled: false),
        new(QuoteSource.Currency, "EURCHF", "EUR/CHF", "Ευρώ / Φράγκο Ελβετίας", "Euro / Swiss franc", "", enabled: false),
        new(QuoteSource.Currency, "USDJPY", "USD/JPY", "Δολάριο / Γιεν", "US dollar / Japanese yen", "", enabled: false),
        new(QuoteSource.Currency, "GBPUSD", "GBP/USD", "Στερλίνα / Δολάριο", "British pound / US dollar", "", enabled: false),
        // Energy (daily EIA data)
        new(QuoteSource.Energy, "DCOILBRENTEU", "BRENT", "Πετρέλαιο Brent", "Brent crude", "$/bbl"),
        new(QuoteSource.Energy, "DCOILWTICO", "WTI", "Πετρέλαιο WTI", "WTI crude", "$/bbl"),
        new(QuoteSource.Energy, "DHHNGSP", "NG", "Φυσικό αέριο (Henry Hub)", "Natural gas (Henry Hub)", "$/MMBtu"),
    };
}

/// <summary>One day of trading: open, high, low and close. <see cref="Exact"/> is false when it was only sampled from the program's own refreshes (or has just a close).</summary>
public readonly record struct Candle(string Day, decimal Open, decimal High, decimal Low, decimal Close, bool Exact);

/// <summary>Remembers the last price of each instrument per day, to know the previous close (the sources give no history).</summary>
public sealed partial class QuoteStore
{
    private readonly string path;
    private readonly Dictionary<string, SortedDictionary<string, decimal>> days = new(StringComparer.OrdinalIgnoreCase);
    private readonly object gate = new();
    private readonly Dictionary<string, SortedDictionary<string, Candle>> candles = new(StringComparer.OrdinalIgnoreCase);
    private readonly string candlePath;
    private readonly string backfillPath;
    private readonly Dictionary<string, string> backfill = new(StringComparer.OrdinalIgnoreCase);
    private bool daysDirty, candlesDirty, backfillDirty;
    private bool daysBlocked, candlesBlocked, backfillBlocked;
    private const int MaxHistoryBytes = 64 * 1024 * 1024;
    private DateTimeOffset lastSaveAttempt = DateTimeOffset.MinValue;
    public static readonly TimeSpan SaveInterval = TimeSpan.FromMinutes(1);

    /// <summary>The price cache; the folder can be redirected with the environment variable OPSISNEWSCRAWLER_DATA (a test aid, e.g. for screenshots with made-up data).</summary>
    public static string DefaultPath => Path.Combine(CrawlerDataPaths.Root, "quotes-cache.json");

    public QuoteStore(string? path = null)
    {
        this.path = path ?? DefaultPath;
        candlePath = Path.Combine(Path.GetDirectoryName(this.path) ?? "", Path.GetFileNameWithoutExtension(this.path) + "-ohlc.json");
        backfillPath = Path.Combine(Path.GetDirectoryName(this.path) ?? "", Path.GetFileNameWithoutExtension(this.path) + "-backfill.json");
        LoadCandles();
        try
        {
            if (!File.Exists(this.path)) return;
            var data = BoundedLocalFile.ReadJson<Dictionary<string, Dictionary<string, decimal>>>(this.path, MaxHistoryBytes);
            if (data is null) return;
            foreach (var (code, perDay) in data)
            {
                if (string.IsNullOrWhiteSpace(code) || perDay is null) continue;
                var series = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
                foreach (var (day, close) in perDay.Where(p => !string.IsNullOrWhiteSpace(p.Key))
                    .OrderBy(p => p.Key, StringComparer.Ordinal).TakeLast(130))
                    series[day] = close;
                if (series.Count > 0) days[code] = series;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            daysBlocked = RecoveryBlocked(this.path, ex);
        }
    }

    private static bool RecoveryBlocked(string file, Exception ex) =>
        ex is not (JsonException or NotSupportedException) || !SafeFile.TryKeepAsBad(file);

    /// <summary>Last price seen on a given day (yyyyMMdd).</summary>
    public void Record(string code, string day, decimal price)
    {
        lock (gate)
        {
            RestoreColdForWrite(code);
            if (!days.TryGetValue(code, out var perDay)) days[code] = perDay = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
            if (!perDay.TryGetValue(day, out var previousPrice) || previousPrice != price)
            { perDay[day] = price; daysDirty = true; }
            while (perDay.Count > 130) { perDay.Remove(perDay.Keys.First()); daysDirty = true; }
            // The same price also feeds the day's candle: the first price seen is the open, the extremes are the high and low.
            if (!candles.TryGetValue(code, out var cs)) candles[code] = cs = new SortedDictionary<string, Candle>(StringComparer.Ordinal);
            var next = cs.TryGetValue(day, out var c)
                ? c.Exact ? c with { Close = price, High = Math.Max(c.High, price), Low = Math.Min(c.Low, price) }
                          : new Candle(day, c.Open, Math.Max(c.High, price), Math.Min(c.Low, price), price, false)
                : new Candle(day, price, price, price, price, false);
            if (!cs.TryGetValue(day, out var existing) || existing != next)
            { cs[day] = next; candlesDirty = true; }
            while (cs.Count > 400) { cs.Remove(cs.Keys.First()); candlesDirty = true; }
        }
    }

    /// <summary>Published daily observations (not OHLC). Replace a revised
    /// close atomically in both in-memory series without inventing a high/low,
    /// or transferring old mixed-basis candles.</summary>
    public void RecordPublishedCloses(string code,IEnumerable<(DateTime Day,decimal Value)> observations)
    {
        var rows=observations.Where(p=>p.Value>0&&p.Day.Date<=DateTime.UtcNow.Date)
            .GroupBy(p=>p.Day.Date).Where(g=>g.Select(p=>p.Value).Distinct().Count()==1)
            .Select(g=>g.First()).OrderBy(p=>p.Day).TakeLast(400).ToArray();
        if(rows.Length==0)return;
        lock(gate)
        {
            RestoreColdForWrite(code);
            if(!days.TryGetValue(code,out var closes))days[code]=closes=new SortedDictionary<string,decimal>(StringComparer.Ordinal);
            if(!candles.TryGetValue(code,out var cs))candles[code]=cs=new SortedDictionary<string,Candle>(StringComparer.Ordinal);
            foreach(var p in rows)
            {
                var day=p.Day.ToString("yyyyMMdd",CultureInfo.InvariantCulture);
                var candle=new Candle(day,p.Value,p.Value,p.Value,p.Value,false);
                if(!closes.TryGetValue(day,out var old)||old!=p.Value){closes[day]=p.Value;daysDirty=true;}
                if(!cs.TryGetValue(day,out var existing)||existing!=candle){cs[day]=candle;candlesDirty=true;}
            }
            while(closes.Count>130){closes.Remove(closes.Keys.First());daysDirty=true;}
            while(cs.Count>400){cs.Remove(cs.Keys.First());candlesDirty=true;}
        }
    }

    /// <summary>The exact open, high, low and close of a day (from a source that publishes every trade); replaces what was sampled.</summary>
    public void RecordCandle(string code, string day, decimal open, decimal high, decimal low, decimal close)
    {
        lock (gate)
        {
            RestoreColdForWrite(code);
            if (!candles.TryGetValue(code, out var cs)) candles[code] = cs = new SortedDictionary<string, Candle>(StringComparer.Ordinal);
            var next = new Candle(day, open, high, low, close, true);
            if (!cs.TryGetValue(day, out var existing) || existing != next)
            { cs[day] = next; candlesDirty = true; }
            while (cs.Count > 400) { cs.Remove(cs.Keys.First()); candlesDirty = true; }
        }
    }

    /// <summary>Daily candles, oldest first. Days that only have a closing price (stored before candles existed) are drawn from the previous close.</summary>
    public IReadOnlyList<Candle> Candles(string code)
    {
        lock (gate)
        {
            var result = new SortedDictionary<string, Candle>(StringComparer.Ordinal);
            var (closes, cs) = ReadSeries(code);
            if (closes is not null)
            {
                decimal? prev = null;
                foreach (var (day, close) in closes)
                {
                    var open = prev ?? close;
                    result[day] = new Candle(day, open, Math.Max(open, close), Math.Min(open, close), close, false);
                    prev = close;
                }
            }
            if (cs is not null) foreach (var (day, c) in cs) result[day] = c;
            return result.Values.ToList();
        }
    }

    /// <summary>Count the same union as Candles without constructing a sorted snapshot.</summary>
    public int CandleCount(string code)
    {
        lock (gate)
        {
            if (!days.ContainsKey(code) && !candles.ContainsKey(code) && coldCounts.TryGetValue(code, out var cachedCount)) return cachedCount;
            var (closes, cs) = ReadSeries(code);
            if (closes is null) return cs?.Count ?? 0;
            if (cs is null) return closes.Count;
            var count = cs.Count;
            foreach (var day in closes.Keys)
                if (!cs.ContainsKey(day)) count++;
            return count;
        }
    }

    /// <summary>The day (yyyyMMdd) history was last asked for from an optional history source, or null.</summary>
    public string? BackfillDay(string code)
    {
        lock (gate) return backfill.GetValueOrDefault(code) ?? ReadCold(code)?.Backfill;
    }

    public void MarkBackfill(string code, string day)
    {
        lock (gate)
        {
            RestoreColdForWrite(code);
            if (!backfill.TryGetValue(code, out var old) || old != day)
            { backfill[code] = day; backfillDirty = true; }
        }
    }

    /// <summary>Adds days from a history source: exact candles from the trade file are kept, other days are added or replaced; closes are added where missing.</summary>
    public void MergeCandles(string code, IEnumerable<Candle> incoming)
    {
        lock (gate)
        {
            RestoreColdForWrite(code);
            if (!candles.TryGetValue(code, out var cs)) candles[code] = cs = new SortedDictionary<string, Candle>(StringComparer.Ordinal);
            if (!days.TryGetValue(code, out var closes)) days[code] = closes = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
            foreach (var c in incoming)
            {
                if (!cs.TryGetValue(c.Day, out var have) || (!have.Exact && have != c))
                { cs[c.Day] = c; candlesDirty = true; }
                if (closes.TryAdd(c.Day, c.Close)) daysDirty = true;
            }
            while (cs.Count > 400) { cs.Remove(cs.Keys.First()); candlesDirty = true; }
            while (closes.Count > 130) { closes.Remove(closes.Keys.First()); daysDirty = true; }
        }
    }

    private void LoadCandles()
    {
        try
        {
            if (File.Exists(backfillPath))
                foreach (var (k, v) in BoundedLocalFile.ReadJson<Dictionary<string, string>>(backfillPath, MaxHistoryBytes) ?? new())
                    if (!string.IsNullOrWhiteSpace(k) && !string.IsNullOrWhiteSpace(v)) backfill[k] = v;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            backfillBlocked = RecoveryBlocked(backfillPath, ex);
        }
        try
        {
            if (!File.Exists(candlePath)) return;
            var data = BoundedLocalFile.ReadJson<Dictionary<string, Dictionary<string, decimal[]>>>(candlePath, MaxHistoryBytes);
            if (data is null) return;
            foreach (var (code, perDay) in data)
            {
                if (string.IsNullOrWhiteSpace(code) || perDay is null) continue;
                var cs = new SortedDictionary<string, Candle>(StringComparer.Ordinal);
                foreach (var (day, v) in perDay.OrderBy(p => p.Key, StringComparer.Ordinal))
                    if (!string.IsNullOrWhiteSpace(day) && v is { Length: >= 5 })
                        cs[day] = new Candle(day, v[0], v[1], v[2], v[3], v[4] != 0);
                while (cs.Count > 400) cs.Remove(cs.Keys.First());
                if (cs.Count > 0) candles[code] = cs;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            candlesBlocked = RecoveryBlocked(candlePath, ex);
        }
    }

    /// <summary>The stored closing prices of an instrument, oldest first (up to about 130 days, kept as the program runs).</summary>
    public IReadOnlyList<decimal> History(string code)
    {
        lock (gate) return ReadSeries(code).Closes?.Values.ToList() ?? new List<decimal>();
    }

    /// <summary>The codes of every instrument that has stored prices.</summary>
    public IReadOnlyList<string> Codes()
    {
        lock (gate) return days.Keys.Concat(candles.Keys).Concat(ColdCodes()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Last price of the latest day before <paramref name="day"/>, or null.</summary>
    public decimal? PreviousClose(string code, string day)
    {
        lock (gate)
        {
            var perDay = ReadSeries(code).Closes;
            if (perDay is null) return null;
            var before = perDay.Keys.Where(k => string.CompareOrdinal(k, day) < 0).LastOrDefault();
            return before is null ? null : perDay[before];
        }
    }

    /// <summary>Provider refreshes coalesce writes; the existing minute tick and shutdown flush the final changes.</summary>
    public void SaveIfDue(DateTimeOffset? now = null) => SaveCore(now ?? DateTimeOffset.UtcNow, false);

    public void Save() => SaveCore(DateTimeOffset.UtcNow, true);

    private void SaveCore(DateTimeOffset now, bool force)
    {
        lock (gate)
        {
            if (!daysDirty && !candlesDirty && !backfillDirty) return;
            if (!force && now >= lastSaveAttempt && now - lastSaveAttempt < SaveInterval) return;
            lastSaveAttempt = now;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                // Hold the store gate through the commit so concurrent providers cannot overwrite a newer snapshot.
                if (daysDirty && !daysBlocked)
                {
                    SafeFile.WriteAllTextIfChanged(path, JsonSerializer.Serialize(days));
                    daysDirty = false;
                }
                if (candlesDirty && !candlesBlocked)
                {
                    SafeFile.WriteAllTextIfChanged(candlePath, JsonSerializer.Serialize(candles.ToDictionary(kv => kv.Key,
                        kv => kv.Value.ToDictionary(d => d.Key, d => new[] { d.Value.Open, d.Value.High, d.Value.Low, d.Value.Close, d.Value.Exact ? 1m : 0m }))));
                    candlesDirty = false;
                }
                if (backfillDirty && !backfillBlocked)
                {
                    SafeFile.WriteAllTextIfChanged(backfillPath, JsonSerializer.Serialize(backfill));
                    backfillDirty = false;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

public interface IQuoteProvider
{
    QuoteSource Source { get; }
    /// <summary>Never throws for network/format problems: returns what it could get (possibly nothing).</summary>
    Task<IReadOnlyList<MarketQuote>> FetchAsync(IReadOnlyList<QuoteInstrument> instruments, CancellationToken ct);
}

/// <summary>Shared HTTP client settings for all quote providers.</summary>
internal static class QuoteHttp
{
    /// <summary>A token that is cancelled by the caller or after <paramref name="seconds"/>: one slow server must not hold everything up.</summary>
    public static CancellationTokenSource Limit(CancellationToken ct, int seconds)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(seconds));
        return cts;
    }

    public static HttpClient Create()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(40), MaxResponseContentBufferSize = 32 * 1024 * 1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; OpsisNewsCrawler)");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        return client;
    }
}

/// <summary>
/// Euronext Athens official delayed trade files (15 min, free): the last price of each ISIN is the row with the latest trade time.
/// The files are cumulative for the day and ~7 MB, so a new one is only downloaded when the listing shows a newer file.
/// </summary>
public sealed class AthensDelayedFileProvider : IQuoteProvider
{
    /// <summary>
    /// Every Greek share (ISIN "GRS...", venues XATH and ENAX) with at least two trades in the newest delayed file:
    /// the list of Athens shares the user can pick from. Never throws for network problems (returns what it has).
    /// </summary>
    internal static async Task<HashSet<string>> ReadIsinsAsync(HttpClient http, CancellationToken ct)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            var html = await http.GetStringAsync(ListUrl, ct).ConfigureAwait(false);
            var newest = FileRx.Matches(html).Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal).LastOrDefault();
            if (newest is null) return result;
            using var response = await http.GetAsync(Base + newest, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var reader = new StreamReader(stream);
            await reader.ReadLineAsync(ct).ConfigureAwait(false);
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            string? line;
            while ((line = await reader.ReadLineAsync(ct).ConfigureAwait(false)) is not null)
            {
                var f = line.Split(';');
                if (f.Length < 16 || !f[1].StartsWith("GRS", StringComparison.Ordinal) || f[15] is not ("XATH" or "ENAX")) continue;
                counts[f[1]] = counts.GetValueOrDefault(f[1]) + 1;
            }
            foreach (var (isin, n) in counts) if (n >= 2) result.Add(isin);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
        }
        return result;
    }

    private const string Base = "https://athens.euronext.com";
    private const string ListUrl = Base + "/en/market-data/data-services/delayed-feed";
    private static readonly Regex FileRx = new(@"/en/market-data/data-services/trade-document/PO_DAILY/Daily_PostTrade_(\d{8})_(\d{2}\.\d{2}\.\d{2})\.csv", RegexOptions.Compiled);

    private readonly HttpClient http = QuoteHttp.Create();
    private readonly QuoteStore store;
    private string? lastFile;
    private IReadOnlyList<MarketQuote> lastResult = Array.Empty<MarketQuote>();
    private string lastWatchKey = "";
    private DateTimeOffset lastCheck = DateTimeOffset.MinValue;

    public AthensDelayedFileProvider(QuoteStore store)
    {
        this.store = store;
        http.Timeout = TimeSpan.FromSeconds(120); // the day file is ~7 MB; slow links need time
    }

    public QuoteSource Source => QuoteSource.Athens;

    internal static bool TryTradeTime(string value, DateTimeOffset now, out DateTimeOffset at)
    {
        at = default;
        // A missing/invalid timestamp is not an observation made at download time.
        if (string.IsNullOrWhiteSpace(value) || !value.Contains('T') && !value.Contains(':')) return false;
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out at)
            && at > DateTimeOffset.MinValue.AddYears(1) && at <= now.AddMinutes(5);
    }

    public async Task<IReadOnlyList<MarketQuote>> FetchAsync(IReadOnlyList<QuoteInstrument> instruments, CancellationToken ct)
    {
        if (instruments.Count == 0) return Array.Empty<MarketQuote>();
        // The listing page is ~250 KB and a new file appears every 15 minutes: look at most every 5 minutes.
        var watch = string.Join(",", instruments.Select(i => i.Code));
        if (lastResult.Count > 0 && watch == lastWatchKey && DateTimeOffset.UtcNow - lastCheck < TimeSpan.FromMinutes(5)) return lastResult;
        lastCheck = DateTimeOffset.UtcNow;
        try
        {
            var html = await http.GetStringAsync(ListUrl, ct).ConfigureAwait(false);
            var newest = FileRx.Matches(html).Select(m => (Url: m.Value, Day: m.Groups[1].Value, Time: m.Groups[2].Value))
                .OrderBy(f => f.Day + f.Time, StringComparer.Ordinal).LastOrDefault();
            if (newest.Url is null)
            {
                Log.Write("Athens prices: no trade file link found on the page");
                return Array.Empty<MarketQuote>();
            }

            var watchKey = string.Join(",", instruments.Select(i => i.Code));
            if (newest.Url == lastFile && watchKey == lastWatchKey) return lastResult;

            // Settings from older versions may contain duplicate ISINs. Never let one duplicate
            // abort the entire Athens feed; keep the first matching instrument.
            var wanted = new Dictionary<string, QuoteInstrument>(StringComparer.Ordinal);
            foreach (var instrument in instruments) wanted.TryAdd(instrument.Code, instrument);
            var last = new Dictionary<string, (DateTimeOffset At, decimal Price)>(StringComparer.Ordinal);
            var first = new Dictionary<string, (DateTimeOffset At, decimal Price)>(StringComparer.Ordinal);
            var high = new Dictionary<string, decimal>(StringComparer.Ordinal);
            var low = new Dictionary<string, decimal>(StringComparer.Ordinal);

            using var response = await http.GetAsync(Base + newest.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var reader = new StreamReader(stream);
            await reader.ReadLineAsync(ct).ConfigureAwait(false); // header: trading_date_time;isin_code;price;...;canc;amnd;...
            string? line;
            while ((line = await reader.ReadLineAsync(ct).ConfigureAwait(false)) is not null)
            {
                var f = line.Split(';');
                if (f.Length < 15 || !wanted.ContainsKey(f[1])) continue;
                if (f[13].Length > 0) continue; // cancelled trade
                if (!decimal.TryParse(f[2], NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price <= 0) continue;
                if (!TryTradeTime(f[0], DateTimeOffset.UtcNow, out var at)) continue;
                if (!last.TryGetValue(f[1], out var l) || at > l.At) last[f[1]] = (at, price);
                if (!first.TryGetValue(f[1], out var fi) || at < fi.At) first[f[1]] = (at, price);
                if (!high.TryGetValue(f[1], out var hi) || price > hi) high[f[1]] = price;
                if (!low.TryGetValue(f[1], out var lo) || price < lo) low[f[1]] = price;
            }

            var results = new List<MarketQuote>();
            foreach (var inst in instruments)
            {
                if (!last.TryGetValue(inst.Code, out var l)) continue;
                store.Record(inst.Code, newest.Day, l.Price);
                if (first.TryGetValue(inst.Code, out var firstTrade)) // the file holds every trade of the day: an exact candle
                    store.RecordCandle(inst.Code, newest.Day, firstTrade.Price, high[inst.Code], low[inst.Code], l.Price);
                var prev = store.PreviousClose(inst.Code, newest.Day);
                var fromOpen = false;
                if (prev is null && first.TryGetValue(inst.Code, out var fi) && fi.Price > 0)
                {
                    prev = fi.Price;
                    fromOpen = true;
                }
                decimal? change = prev is > 0 ? Math.Round((l.Price - prev.Value) / prev.Value * 100, 2) : null;
                var asOf = l.At;
                results.Add(new MarketQuote(inst.Symbol, inst.NameEn, l.Price, change, asOf, Delayed: true, ChangeFromOpen: fromOpen) { InstrumentKey = QuoteService.KeyOf(inst) });
            }
            store.SaveIfDue();
            lastFile = newest.Url;
            lastWatchKey = watchKey;
            lastResult = results;
            return results;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            Log.Write($"Athens prices: {ex.GetType().Name}: {ex.Message}");
            return Array.Empty<MarketQuote>(); // the service shows its stored copy, labelled
        }
    }
}

/// <summary>gold-api.com: free spot prices for metals, no API key. Prices are real time (not delayed).</summary>
public sealed class GoldApiMetalsProvider : IQuoteProvider
{
    private readonly HttpClient http = QuoteHttp.Create();
    private readonly QuoteStore store;
    private IReadOnlyList<MarketQuote> lastResult = Array.Empty<MarketQuote>();

    private readonly QuoteSource source;

    public GoldApiMetalsProvider(QuoteStore store, QuoteSource source = QuoteSource.Metals)
    {
        this.store = store;
        this.source = source;
    }

    public QuoteSource Source => source;

    public async Task<IReadOnlyList<MarketQuote>> FetchAsync(IReadOnlyList<QuoteInstrument> instruments, CancellationToken ct)
    {
        if (instruments.Count == 0) return Array.Empty<MarketQuote>();
        var tasks = instruments.Select(i => FetchOne(i, ct)).ToList();
        var done = await Task.WhenAll(tasks).ConfigureAwait(false);
        var results = done.Where(q => q is not null).Select(q => q!).ToList();
        if (results.Count == 0) return Array.Empty<MarketQuote>(); // the service shows its stored copy, labelled
        store.SaveIfDue();
        lastResult = results;
        return results;
    }

    private async Task<MarketQuote?> FetchOne(QuoteInstrument inst, CancellationToken ct)
    {
        try
        {
            using var limit = QuoteHttp.Limit(ct, 15);
            using var doc = JsonDocument.Parse(await http.GetStringAsync($"https://api.gold-api.com/price/{Uri.EscapeDataString(inst.Code)}", limit.Token).ConfigureAwait(false));
            if (!doc.RootElement.TryGetProperty("price", out var p) || !p.TryGetDecimal(out var price) || price <= 0) return null;
            var now = DateTimeOffset.UtcNow;
            if (!doc.RootElement.TryGetProperty("updatedAt", out var u) || u.ValueKind != JsonValueKind.String ||
                !DateTimeOffset.TryParse(u.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var asOf) ||
                asOf > now.AddMinutes(5)) return null; // never invent a fresh observation time
            var day = asOf.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            store.Record(inst.StoreKey,day,price);
            var prev=store.PreviousClose(inst.StoreKey,day);
            decimal? change = prev is > 0 ? Math.Round((price - prev.Value) / prev.Value * 100, 2) : null;
            return new MarketQuote(inst.Symbol, inst.NameEn, price, change, asOf, Delayed: now - asOf > TimeSpan.FromMinutes(30)) { InstrumentKey = QuoteService.KeyOf(inst) };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or FormatException)
        {
            if (!ct.IsCancellationRequested) Log.Write($"gold-api {inst.Code}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }
}

/// <summary>
/// Oil and gas: public FRED CSV and EIA daily data, without credentials.
/// The existing optional unofficial Yahoo path remains opt-in; the newer dated value is selected.
/// </summary>
public sealed class FredEnergyProvider : IQuoteProvider
{
    private readonly HttpClient http;
    internal const int MaxFredBytes=1024*1024, MaxEiaBytes=8*1024*1024;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (MarketQuote? Quote, DateTimeOffset At)> fredCache = new(StringComparer.Ordinal);

    private readonly QuoteStore? store;
    // Keep the existing constructor signature; no additional provider calls.
    public FredEnergyProvider(QuoteStore? store=null):this(store,new HttpClientHandler
        {AllowAutoRedirect=false,UseCookies=false}){}
    internal FredEnergyProvider(QuoteStore? store,HttpMessageHandler handler)
    {
        this.store=store;
        http=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(40)};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; OpsisNewsCrawler)");
    }
    private async Task<string?> ReadDailyAsync(string url,int maxBytes,CancellationToken ct)
    {
        using var response=await http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes=await DownloadPolicy.ReadLimitedBytesAsync(response.Content,maxBytes,ct).ConfigureAwait(false);
        return bytes is null?null:System.Text.Encoding.UTF8.GetString(bytes);
    }

    public QuoteSource Source => QuoteSource.Energy;

    public async Task<IReadOnlyList<MarketQuote>> FetchAsync(IReadOnlyList<QuoteInstrument> instruments, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        instruments=instruments.Where(i=>i.Source==QuoteSource.Energy&&EiaDaily.Pages.ContainsKey(i.Code)).ToArray();
        if (instruments.Count == 0) return Array.Empty<MarketQuote>();

        // Hermes requires credentials since the 2026 upgrade. Do not probe a key-required endpoint.
        // Preserve the existing optional Yahoo path; it does not supply or require a key.
        var live = await FetchYahooAsync(instruments, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        // A futures contract is not the requested spot instrument. Always keep the official
        // spot observation, and offer a separately identified optional futures reference.
        var daily = await FetchFredAsync(instruments, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        store?.SaveIfDue();

        var results = new List<MarketQuote>();
        foreach (var inst in instruments)
        {
            live.TryGetValue(inst.Code, out var p);
            daily.TryGetValue(inst.Code, out var f);
            if (f is not null && results.All(r => r.InstrumentKey != f.InstrumentKey || r.Basis != f.Basis)) results.Add(f);
            if (p is not null && (f is null || p.AsOf > f.AsOf) &&
                results.All(r => r.InstrumentKey != p.InstrumentKey || r.Basis != p.Basis)) results.Add(p);
        }
        return results;
    }

    /// <summary>The Yahoo Finance futures that stand for the three FRED series (Brent, WTI, Henry Hub gas).</summary>
    internal static readonly IReadOnlyDictionary<string, string> YahooSymbols = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["DCOILBRENTEU"] = "BZ=F", ["DCOILWTICO"] = "CL=F", ["DHHNGSP"] = "NG=F"
    };

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (MarketQuote? Quote, DateTimeOffset At)> yahooCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Opt-in and unofficial (see docs/DATA-SOURCES.md): one request per instrument, at most every 15 minutes, never in a burst. Empty when Yahoo is off or blocked.</summary>
    private async Task<Dictionary<string, MarketQuote>> FetchYahooAsync(IReadOnlyList<QuoteInstrument> instruments, CancellationToken ct)
    {
        var result = new Dictionary<string, MarketQuote>(StringComparer.Ordinal);
        if (!YahooAccess.Enabled || YahooAccess.IsBlocked) return result;
        var first = true;
        foreach (var inst in instruments.Where(i => YahooSymbols.ContainsKey(i.Code)))
        {
            if (yahooCache.TryGetValue(inst.Code, out var cached) && DateTimeOffset.UtcNow - cached.At < YahooAccess.MinInterval)
            {
                if (cached.Quote is { } known) result[inst.Code] = known;
                continue;
            }
            if (!YahooAccess.Enabled || YahooAccess.IsBlocked || ct.IsCancellationRequested) break;
            if (!first) await Task.Delay(1100, ct).ConfigureAwait(false);
            first = false;
            if (!YahooAccess.Enabled || YahooAccess.IsBlocked || ct.IsCancellationRequested) break;
            if (!FinanceSourcePolicy.TryReserveQuote(yahooCache, inst.Code, DateTimeOffset.UtcNow)) continue;
            try
            {
                using var response = await YahooHistory.Http.GetAsync(string.Format(YahooHistory.ChartUrl, Uri.EscapeDataString(YahooSymbols[inst.Code])), ct).ConfigureAwait(false);
                if ((int)response.StatusCode is 401 or 403 or 429) { YahooAccess.Block(((int)response.StatusCode).ToString()); break; }
                if (!response.IsSuccessStatusCode) continue;
                var snap = YahooHistory.ParseSnapshot(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
                if (snap is null || snap.Price <= 0) continue;
                decimal? change = snap.PreviousClose is > 0 ? Math.Round((snap.Price - snap.PreviousClose.Value) / snap.PreviousClose.Value * 100, 2) : null;
                if (snap.At > DateTimeOffset.UtcNow.AddMinutes(5)) continue;
                var quote = new MarketQuote(YahooSymbols[inst.Code], inst.NameEn, snap.Price, change, snap.At, Delayed: true)
                    { InstrumentKey = QuoteService.KeyOf(inst), Basis = MarketPriceBasis.FuturesReference, ObservationProvider = "Yahoo Finance" };
                yahooCache[inst.Code] = (quote, DateTimeOffset.UtcNow);
                result[inst.Code] = quote;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
            {
                if (ct.IsCancellationRequested) throw;
                Log.Write($"Yahoo energy {inst.Code}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        return result;
    }

    /// <summary>FRED daily series. The series change once a day, so each one is asked for at most hourly.</summary>
    internal async Task<Dictionary<string, MarketQuote>> FetchFredAsync(IReadOnlyList<QuoteInstrument> wanted, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Keep this official-only path independent of optional Yahoo settings.
        wanted=wanted.Where(i=>i.Source==QuoteSource.Energy&&EiaDaily.Pages.ContainsKey(i.Code))
            .GroupBy(i=>i.Code,StringComparer.Ordinal).Select(g=>g.First()).ToArray();
        var result = new Dictionary<string, MarketQuote>(StringComparer.Ordinal);
        var todo = new List<QuoteInstrument>();
        foreach (var inst in wanted)
        {
            // Reserve before I/O, including failed attempts. An empty result
            // from either public endpoint must not lead to repeated bursts.
            if (FinanceSourcePolicy.TryReserveQuote(fredCache, inst.Code, DateTimeOffset.UtcNow, TimeSpan.FromHours(1)))
                todo.Add(inst);
            else if (fredCache.TryGetValue(inst.Code, out var cached) && cached.Quote is { } known)
                result[inst.Code] = known;
        }
        if (todo.Count == 0) return result;

        var since = DateTime.UtcNow.AddDays(-20).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var fetched = await Task.WhenAll(todo.Select(inst => FetchOne(inst, since, ct))).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        for (var k = 0; k < todo.Count; k++)
        {
            var code = todo[k].Code;
            if (fetched[k] is { } quote)
            {
                var previous = fredCache.TryGetValue(code, out var cached) ? cached.Quote : null;
                // An older reply is not a new successful observation of the last known price.
                var newest = previous is not null && previous.AsOf > quote.AsOf
                    ? previous with { ProviderRetained = true } : quote with { ProviderRetained = false };
                fredCache[code] = (newest, DateTimeOffset.UtcNow);
                result[code] = newest;
            }
            else if (fredCache.TryGetValue(code, out var old) && old.Quote is { } known)
            {
                var retained = known with { ProviderRetained = true };
                fredCache[code] = (retained, old.At);
                result[code] = retained;
            }
        }
        return result;
    }

    private async Task<MarketQuote?> FetchOne(QuoteInstrument inst, string since, CancellationToken ct)
    {
        try
        {
            using var limit = QuoteHttp.Limit(ct, 15);
            var csv = await ReadDailyAsync($"https://fred.stlouisfed.org/graph/fredgraph.csv?id={Uri.EscapeDataString(inst.Code)}&cosd={since}",MaxFredBytes,limit.Token).ConfigureAwait(false);
            List<(DateTime Day,decimal Value)> points = csv is null?new():ParseDailyCsv(csv, DateTime.UtcNow.Date, inst.Code);
            if (points.Count == 0)
            {
                // FRED answered with something that is not the CSV (a bot-check page): use the EIA history pages instead.
                if (!fredWarned) { fredWarned = true; Log.Write("FRED did not return a CSV (bot check?): using the EIA daily prices for oil and gas."); }
                return await FetchEia(inst, ct).ConfigureAwait(false);
            }
            ct.ThrowIfCancellationRequested();
            store?.RecordPublishedCloses(inst.StoreKey,points);
            var last=points[^1];
            decimal? change=points.Count>1&&points[^2].Value>0?Math.Round((last.Value-points[^2].Value)/points[^2].Value*100,2):null;
            var fred = new MarketQuote(inst.Symbol, inst.NameEn, last.Value, change, new DateTimeOffset(last.Day, TimeSpan.Zero), Delayed: true)
                { InstrumentKey = QuoteService.KeyOf(inst), Basis = MarketPriceBasis.Spot, ObservationProvider = "FRED" };
            // A successful HTTP/CSV result is not proof of freshness. Consult the existing alternative, at the same hourly cadence.
            if (!NeedsDailyAlternative(fred, DateTimeOffset.UtcNow)) return fred;
            var eia=await FetchEia(inst,ct,last.Day).ConfigureAwait(false);
            Log.Write($"Energy {inst.Code}: FRED observation {fred.AsOf:yyyy-MM-dd}, EIA observation {(eia is null ? "unavailable" : eia.AsOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))}.");
            return NewestDaily(fred, eia);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            if (!ct.IsCancellationRequested) Log.Write($"FRED {inst.Code}: {ex.GetType().Name}: {ex.Message}");
            return ct.IsCancellationRequested ? null : await FetchEia(inst, ct).ConfigureAwait(false);
        }
    }

    internal static List<(DateTime Day, decimal Value)> ParseDailyCsv(string csv, DateTime through, string? expectedSeries = null)
    {
        // A valid-looking numeric column is not evidence that the response is
        // the requested benchmark. Reject wrong series, HTML and headerless data.
        using var reader = new StringReader(csv);
        var header = reader.ReadLine()?.TrimStart('\uFEFF').Split(',');
        if (header is not { Length: 2 }) return new();
        var dateColumn = header[0].Trim();
        var series = header[1].Trim();
        if ((!dateColumn.Equals("observation_date", StringComparison.OrdinalIgnoreCase) &&
             !dateColumn.Equals("DATE", StringComparison.OrdinalIgnoreCase)) ||
            !EiaDaily.Pages.ContainsKey(series) ||
            (expectedSeries is not null && !series.Equals(expectedSeries, StringComparison.Ordinal)))
            return new();

        var points = new Dictionary<DateTime, decimal>();
        var conflicts = new HashSet<DateTime>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var f = line.Trim().Split(',');
            if (f.Length != 2 || !DateTime.TryParseExact(f[0].Trim(), "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) || day.Date > through.Date) continue;
            if (!decimal.TryParse(f[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var value) || value <= 0) continue;
            if (points.TryGetValue(day, out var prior) && prior != value) conflicts.Add(day);
            else points[day] = value;
        }
        return points.Where(p => !conflicts.Contains(p.Key)).OrderBy(p => p.Key)
            .Select(p => (p.Key, p.Value)).ToList();
    }

    public static bool NeedsDailyAlternative(MarketQuote quote, DateTimeOffset now) =>
        now.UtcDateTime.Date - quote.AsOf.UtcDateTime.Date >= TimeSpan.FromDays(3);

    public static MarketQuote? NewestDaily(MarketQuote? first, MarketQuote? second) =>
        first is null ? second : second is null || first.AsOf >= second.AsOf ? first : second;

    private bool fredWarned;

    private async Task<MarketQuote?> FetchEia(QuoteInstrument inst,CancellationToken ct,DateTime? fredThrough=null)
    {
        if (!EiaDaily.Pages.TryGetValue(inst.Code, out var url)) return null;
        try
        {
            using var limit = QuoteHttp.Limit(ct, 20);
            var html=await ReadDailyAsync(url,MaxEiaBytes,limit.Token).ConfigureAwait(false);
            if(html is null)return null;
            var points=EiaDaily.Parse(html)
                .Where(p=>p.Day.Date<=DateTime.UtcNow.Date).OrderBy(p=>p.Day).ToList();
            ct.ThrowIfCancellationRequested();
            var latest=EiaDaily.Latest(inst,points);
            // FRED's dated observations win their overlapping dates in a mixed
            // successful refresh. EIA adds only later observations in that case.
            store?.RecordPublishedCloses(inst.StoreKey,points.Where(p=>fredThrough is null||p.Day>fredThrough.Value));
            return latest;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            if (!ct.IsCancellationRequested) Log.Write($"EIA {inst.Code}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }
}

/// <summary>
/// Frankfurter (api.frankfurter.dev, open source, free, no key): the ECB euro reference rates, published once per working day
/// (about 16:00 Central European Time). Any pair is computed from the euro rates; the change is against the previous day.
/// </summary>
public sealed class FrankfurterFxProvider : IQuoteProvider
{
    private readonly HttpClient http = QuoteHttp.Create();
    private IReadOnlyList<MarketQuote> lastResult = Array.Empty<MarketQuote>();
    private string lastKey = "";
    private DateTimeOffset lastFetch = DateTimeOffset.MinValue;

    public QuoteSource Source => QuoteSource.Currency;

    internal static bool ValidPair(string code) => code is { Length: 6 } &&
        code.All(c => c is >= 'A' and <= 'Z') && code[..3] != code[3..];

    public async Task<IReadOnlyList<MarketQuote>> FetchAsync(IReadOnlyList<QuoteInstrument> instruments, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pairs = instruments.Where(i => i.Source == QuoteSource.Currency && ValidPair(i.Code)).ToList();
        if (pairs.Count == 0) return Array.Empty<MarketQuote>();
        var key = string.Join(",", pairs.Select(p => p.Code));
        if (key == lastKey && lastResult.Count > 0 && DateTimeOffset.UtcNow - lastFetch < TimeSpan.FromMinutes(30)) return lastResult;

        var codes = pairs.SelectMany(p => new[] { p.Code[..3], p.Code[3..] }).Where(c => c != "EUR").Distinct().ToList();
        try
        {
            using var limit = QuoteHttp.Limit(ct, 15);
            var from = DateTime.UtcNow.AddDays(-8).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var json = await http.GetStringAsync($"https://api.frankfurter.dev/v1/{from}..?base=EUR&symbols={string.Join(",", codes)}", limit.Token).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            var results = ParseRates(json, pairs, DateTime.UtcNow.Date);
            // Empty or malformed data is a provider failure, never a successful
            // result from an earlier request with a different currency selection.
            // QuoteService owns the retained-data display and failure status.
            if (results.Count == 0) return Array.Empty<MarketQuote>();
            lastResult = results;
            lastKey = key;
            lastFetch = DateTimeOffset.UtcNow;
            return results;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or FormatException or KeyNotFoundException or InvalidOperationException or OverflowException)
        {
            ct.ThrowIfCancellationRequested();
            Log.Write($"Currency rates: {ex.GetType().Name}: {ex.Message}");
            return Array.Empty<MarketQuote>();
        }
    }

    internal static IReadOnlyList<MarketQuote> ParseRates(string json, IReadOnlyList<QuoteInstrument> instruments, DateTime through)
    {
        // A numeric table from a different base currency is not an EUR reference table.
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("base", out var basis) || basis.ValueKind != JsonValueKind.String || basis.GetString() != "EUR" ||
            !root.TryGetProperty("rates", out var rates) || rates.ValueKind != JsonValueKind.Object)
            return Array.Empty<MarketQuote>();
        if (root.EnumerateObject().GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            return Array.Empty<MarketQuote>();

        var days = new SortedDictionary<DateTime, Dictionary<string, decimal>>();
        var seen = new HashSet<DateTime>();
        var conflicts = new HashSet<DateTime>();
        foreach (var row in rates.EnumerateObject())
        {
            if (!DateTime.TryParseExact(row.Name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ||
                day > through.Date || row.Value.ValueKind != JsonValueKind.Object) continue;
            if (!seen.Add(day)) { conflicts.Add(day); continue; }
            var values = new Dictionary<string, decimal>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool ambiguous = false;
            foreach (var value in row.Value.EnumerateObject())
            {
                if (!names.Add(value.Name)) { ambiguous = true; break; }
                if (value.Name == "EUR")
                {
                    if (value.Value.ValueKind != JsonValueKind.Number || !value.Value.TryGetDecimal(out var eur) || eur != 1m)
                    { ambiguous = true; break; }
                    continue;
                }
                if (value.Name.Length == 3 && value.Name.All(c => c is >= 'A' and <= 'Z') &&
                    value.Value.ValueKind == JsonValueKind.Number && value.Value.TryGetDecimal(out var v) && v > 0)
                    values[value.Name] = v;
            }
            if (!ambiguous) days[day] = values;
        }
        foreach (var conflict in conflicts) days.Remove(conflict);
        if (days.Count == 0) return Array.Empty<MarketQuote>();

        static decimal? Rate(Dictionary<string, decimal> r, string code) => code == "EUR" ? 1m : r.TryGetValue(code, out var v) ? v : null;
        var results = new List<MarketQuote>();
        // Do not mix dates to fabricate a cross rate. A missing currency in the
        // latest admitted row is a failed instrument, not an earlier live result.
        var latest = days.Last();
        var prior = days.Count > 1 ? days.Reverse().Skip(1).First().Value : null;
        foreach (var p in instruments.Where(i => i.Source == QuoteSource.Currency && ValidPair(i.Code)))
        {
            var (b, q) = (p.Code[..3], p.Code[3..]);
            decimal? Pair(Dictionary<string, decimal> row)
            {
                if (Rate(row, b) is not > 0 || Rate(row, q) is not > 0) return null;
                try { var value = Rate(row, q)!.Value / Rate(row, b)!.Value; return value > 0 ? value : null; }
                catch (OverflowException) { return null; }
            }
            var price = Pair(latest.Value);
            if (price is null) continue;
            var before = prior is null ? null : Pair(prior);
            decimal? change = null;
            if (before is > 0)
                try { change = Math.Round((price.Value - before.Value) / before.Value * 100, 2); }
                catch (OverflowException) { }
            results.Add(new MarketQuote(p.Symbol, p.NameEn, price.Value, change, new DateTimeOffset(latest.Key, TimeSpan.Zero), Delayed: true)
            { InstrumentKey = QuoteService.KeyOf(p), ObservationProvider = "Frankfurter / ECB" });
        }
        return results;
    }
}

/// <summary>What the last run of one price source gave (shown in the settings window).</summary>
public sealed record SourceStatus(QuoteSource Source, DateTimeOffset CheckedAt, int Count, bool Failed, DateTimeOffset? Newest);

/// <summary>Runs all providers for the enabled instruments and turns the prices into strip items.</summary>
public sealed class QuoteService
{
    private readonly Dictionary<QuoteSource, Cached<List<MarketQuote>>> lastGood = new();

    /// <summary>Sources with displayed fallback prices or stale daily energy observations: source → oldest affected observation.</summary>
    public IReadOnlyDictionary<QuoteSource, DateTimeOffset> StaleSources { get; private set; } = new Dictionary<QuoteSource, DateTimeOffset>();

    private void LoadLastGood()
    {
        foreach (var source in Enum.GetValues<QuoteSource>())
            if (DataCache.Load<List<MarketQuote>>("quotes-" + source) is { Data.Count: > 0 } saved) lastGood[source] = saved;
    }

    private static readonly object StatusLock = new();
    private static readonly Dictionary<QuoteSource, SourceStatus> StatusBySource = new();

    /// <summary>The result of the last run of every source that was wanted at least once, in source order.</summary>
    public static IReadOnlyList<SourceStatus> Statuses()
    {
        lock (StatusLock) return StatusBySource.Values.OrderBy(s => s.Source).ToList();
    }

    private static void RecordStatus(QuoteSource source, IReadOnlyList<MarketQuote> quotes, bool failed)
    {
        var status = new SourceStatus(source, DateTimeOffset.Now, quotes.Count, failed, quotes.Count > 0 ? quotes.Max(q => q.AsOf) : null);
        lock (StatusLock) StatusBySource[source] = status;
    }

    private readonly List<IQuoteProvider> providers;

    // A source that fails is not asked again at once: exponential backoff per source and list of wanted codes.
    private readonly Dictionary<QuoteSource, (int Failures, DateTimeOffset RetryAt, string Wanted)> cooling = new();
    private TimeProvider clock = TimeProvider.System;
    private bool persistCache = true;

    internal QuoteService(QuoteStore store, IEnumerable<IQuoteProvider> providers, TimeProvider clock) : this(store)
    {
        this.providers = providers.ToList();
        this.clock = clock;
        persistCache = false;
        lastGood.Clear();
    }

    /// <summary>The user asked for a refresh: every source is tried again now.</summary>
    public void ResetBackoff() { lock (cooling) cooling.Clear(); }

    /// <summary>Failures in a row and the earliest next request of a source, or null when it is not cooling down.</summary>
    public (int Failures, DateTimeOffset RetryAt)? Backoff(QuoteSource source)
    {
        lock (cooling) return cooling.TryGetValue(source, out var c) ? (c.Failures, c.RetryAt) : null;
    }

    /// <summary>Closing prices stored by the providers (for indicators).</summary>
    public QuoteStore Store { get; }

    public QuoteService(QuoteStore? store = null)
    {
        store ??= new QuoteStore();
        Store = store;
        LoadLastGood();
        providers = new()
        {
            new AthensDelayedFileProvider(store), new EuronextListProvider(store), new GoldApiMetalsProvider(store),
            new GoldApiMetalsProvider(store, QuoteSource.Crypto), new FrankfurterFxProvider(), new FredEnergyProvider(store),
            new YahooQuoteProvider(store)
        };
    }

    /// <summary>Every price of the last run, also of instruments that are only in the portfolio (key = <see cref="PortfolioPosition.Key"/> layout).</summary>
    public IReadOnlyDictionary<string, MarketQuote> LatestByKey { get; private set; } = new Dictionary<string, MarketQuote>();

    // The existing quote/alert identity also owns market presentation selection.
    public static string KeyOf(QuoteInstrument i) => $"{i.Source}|{(i.Market ?? "").ToUpperInvariant()}|{(i.Code ?? "").ToUpperInvariant()}";

    private static MarketQuote? MatchQuote(QuoteInstrument instrument, IReadOnlyList<QuoteInstrument> wanted,
        IEnumerable<MarketQuote> quotes, bool allowLegacyLive = false)
    {
        var key = KeyOf(instrument);
        var exact = quotes.Where(q => string.Equals(q.InstrumentKey, key, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(q => q.AsOf).FirstOrDefault();
        if (exact is not null) return exact;
        // Only a live, unambiguous response may use the old symbol-only contract.
        // Old persisted cache entries cannot prove which market or ISIN they belong to.
        if (!allowLegacyLive || wanted.Count(i => string.Equals(i.Symbol, instrument.Symbol, StringComparison.OrdinalIgnoreCase)) != 1) return null;
        return quotes.Where(q => string.IsNullOrEmpty(q.InstrumentKey) &&
                string.Equals(q.Symbol, instrument.Symbol, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(q => q.AsOf).FirstOrDefault();
    }

    /// <summary>The prices of the last run with their instruments (for price alerts).</summary>
    public IReadOnlyList<(QuoteInstrument Instrument, MarketQuote Quote)> LastQuotes { get; private set; } = Array.Empty<(QuoteInstrument, MarketQuote)>();

    /// <summary>All enabled rows from the same existing fetch, including unavailable and retained observations.
    /// Strictly display-only; LastQuotes/LatestByKey remain the actionable snapshot.</summary>
    public IReadOnlyList<MarketDisplayQuote> LastDisplayQuotes { get; private set; } = Array.Empty<MarketDisplayQuote>();

    /// <summary>Sources that gave no price in the last run although prices were wanted (for the message on the bar and the log).</summary>
    public IReadOnlyList<QuoteSource> LastFailed { get; private set; } = Array.Empty<QuoteSource>();

    /// <summary>
    /// Fetches all wanted prices. Every source runs on its own: a slow or broken one never holds the others back, and
    /// <paramref name="progress"/> is called with the prices known so far each time a source has answered.
    /// </summary>
    public async Task<IReadOnlyList<NewsItem>> FetchItemsAsync(IEnumerable<QuoteInstrument> watchlist, bool greek, CancellationToken ct,
        Action<IReadOnlyList<NewsItem>>? progress = null, IEnumerable<QuoteInstrument>? alsoNeeded = null)
    {
        var enabled = watchlist.Where(i => i.Enabled).ToList();
        // What is fetched: what the bars show plus what only the portfolio needs (one download serves both, the providers cache by this list).
        var fetchList = enabled.Concat(alsoNeeded ?? Enumerable.Empty<QuoteInstrument>()).GroupBy(KeyOf).Select(g => g.First())
            .Where(i => i.Source != QuoteSource.Yahoo || YahooAccess.Enabled).ToList();   // Yahoo only when the user switched it on
        var observed = new Dictionary<string, MarketQuote>(StringComparer.OrdinalIgnoreCase);
        var displayed = new Dictionary<string, (MarketQuote Quote, bool Cached)>(StringComparer.OrdinalIgnoreCase);
        var futuresReferences = new Dictionary<string, MarketQuote>(StringComparer.OrdinalIgnoreCase);
        var failed = new List<QuoteSource>();
        var stale = new Dictionary<QuoteSource, DateTimeOffset>();

        void Note(QuoteSource source, string signature, bool ok)
        {
            lock (cooling)
            {
                if (ok) { cooling.Remove(source); return; }
                var failures = cooling.TryGetValue(source, out var c) && c.Wanted == signature ? c.Failures + 1 : 1;
                cooling[source] = (failures, clock.GetUtcNow() + FeedRetryPolicy.Delay(failures), signature);
            }
        }

        async Task<(QuoteSource Source, IReadOnlyList<MarketQuote> Quotes, bool Failed)> Run(IQuoteProvider p)
        {
            var wanted = fetchList.Where(i => i.Source == p.Source).ToList();
            if (wanted.Count == 0) return (p.Source, Array.Empty<MarketQuote>(), false);
            var signature = string.Join(";", wanted.Select(KeyOf).Order(StringComparer.Ordinal));
            lock (cooling)
                if (cooling.TryGetValue(p.Source, out var c) && c.Wanted == signature && c.RetryAt > clock.GetUtcNow())
                    return (p.Source, Array.Empty<MarketQuote>(), true);   // still failed: the stored prices stay, nothing is asked
            try
            {
                var quotes = await p.FetchAsync(wanted, ct).ConfigureAwait(false);
                if (quotes.Count == 0) Log.Write($"{p.Source}: no prices received ({wanted.Count} wanted)");
                Note(p.Source, signature, quotes.Count > 0);
                return (p.Source, quotes, quotes.Count == 0);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Whatever went wrong inside one source (parsing, network, certificates...) stays inside that source.
                Log.Write($"{p.Source}: {ex.GetType().Name}: {ex.Message}");
                Note(p.Source, signature, false);
                return (p.Source, Array.Empty<MarketQuote>(), true);
            }
        }

        List<NewsItem> Build()
        {
            var items = new List<NewsItem>();
            foreach (var inst in enabled) // keep the user's order
            {
                var key = KeyOf(inst);
                var hasSpot = displayed.TryGetValue(key, out var entry);
                if (hasSpot)
                {
                    var item = ToItem(inst, entry.Quote, greek, clock.GetUtcNow());
                    if (entry.Cached)
                        item = item with { Title = "⚠ " + item.Title + " · " + entry.Quote.AsOf.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture), Trend = 0 };
                    items.Add(item);
                }
                if (futuresReferences.TryGetValue(key, out var reference) &&
                    (!hasSpot || reference.AsOf > entry.Quote.AsOf))
                    items.Add(ToItem(inst, reference, greek, clock.GetUtcNow()));
            }
            return items;
        }

        var pending = providers.Select(Run).ToList();
        while (pending.Count > 0)
        {
            var finished = await Task.WhenAny(pending).ConfigureAwait(false);
            pending.Remove(finished);
            var (source, quotes, didFail) = await finished.ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            var wanted = fetchList.Where(i => i.Source == source).ToArray();
            if (wanted.Length == 0) continue;
            lastGood.TryGetValue(source, out var previous);
            var prior = previous?.Data ?? new List<MarketQuote>();
            var spotQuotes = source == QuoteSource.Energy
                ? quotes.Where(q => q.Basis == MarketPriceBasis.Spot).ToArray() : quotes.ToArray();
            if (source == QuoteSource.Energy)
                prior = prior.Where(q => q.Basis == MarketPriceBasis.Spot).ToList();
            var accepted = new List<MarketQuote>();
            var merged = new List<MarketQuote>();
            foreach (var inst in wanted)
            {
                var key = KeyOf(inst);
                var nowAtMatch = clock.GetUtcNow();
                var next = MatchQuote(inst, wanted, spotQuotes.Where(q => q.AsOf != default &&
                    q.AsOf <= nowAtMatch.AddMinutes(5)), allowLegacyLive: true);
                var old = MatchQuote(inst, wanted, prior);
                if (source == QuoteSource.Energy &&
                    MatchQuote(inst, wanted, quotes.Where(q => q.Basis == MarketPriceBasis.FuturesReference)) is { } reference)
                    futuresReferences[key] = reference;
                if (next is not null && (old is null || next.AsOf >= old.AsOf))
                {
                    next = next with { InstrumentKey = key };
                    // A successful HTTP response is not proof of a current observation.
                    // Metals/crypto follow the same 30-minute eligibility rule as price alerts.
                    var now = clock.GetUtcNow();
                    var oldDaily = source == QuoteSource.Energy && FredEnergyProvider.NeedsDailyAlternative(next, now);
                    var oldSpot = (source is QuoteSource.Metals or QuoteSource.Crypto) &&
                        now - next.AsOf > TimeSpan.FromMinutes(30);
                    if (!oldDaily && !oldSpot && !next.ProviderRetained) observed[key] = next;
                    else if (enabled.Any(i => KeyOf(i) == key))
                        stale[source] = stale.TryGetValue(source, out var at) && at < next.AsOf ? at : next.AsOf;
                    displayed[key] = (next, next.ProviderRetained);
                    accepted.Add(next);
                    merged.Add(next);
                }
                else if (old is not null)
                {
                    // Partial failures and older replies may not erase or roll back a known observation.
                    // This is for display only: not portfolio valuation or urgent price alerts.
                    displayed[key] = (old with { Delayed = true }, true);
                    merged.Add(old);
                    if (enabled.Any(i => KeyOf(i) == key))
                        stale[source] = stale.TryGetValue(source, out var at) && at < old.AsOf ? at : old.AsOf;
                }
            }
            if (accepted.Count > 0)
            {
                var copy = new Cached<List<MarketQuote>>(clock.GetUtcNow(), merged);
                lastGood[source] = copy;
                if (persistCache && enabled.Any(i => i.Source == source)) DataCache.Save("quotes-" + source, copy.Data);
            }
            if (enabled.Any(i => i.Source == source))
                RecordStatus(source, accepted, didFail || accepted.Count == 0);
            if (didFail || accepted.Count == 0) failed.Add(source);
            if (displayed.Count > 0 || futuresReferences.Count > 0) progress?.Invoke(Build());
        }
        LastFailed = failed;
        StaleSources = stale;
        LastQuotes = enabled.Where(i => observed.ContainsKey(KeyOf(i)))
            .Select(i => (i, observed[KeyOf(i)])).ToArray();
        LatestByKey = observed;
        var presentation = new List<MarketDisplayQuote>();
        foreach (var inst in enabled)
        {
            var key = KeyOf(inst);
            var hasSpot = displayed.TryGetValue(key, out var spot);
            presentation.Add(new MarketDisplayQuote(inst, hasSpot ? spot.Quote : null, hasSpot && spot.Cached));
            if (futuresReferences.TryGetValue(key, out var reference) && (!hasSpot || reference.AsOf > spot.Quote.AsOf))
                presentation.Add(new MarketDisplayQuote(inst, reference, false));
        }
        LastDisplayQuotes = presentation.ToArray();
        return Build();
    }

    /// <summary>Short provider name for messages ("The connection to ... is not working").</summary>
    public static string ProviderName(QuoteSource source) => source switch
    {
        QuoteSource.Athens => "Euronext Athens",
        QuoteSource.Euronext => "Euronext",
        QuoteSource.Metals or QuoteSource.Crypto => "gold-api.com",
        QuoteSource.Currency => "ECB / Frankfurter",
        QuoteSource.Energy => "EIA / FRED",
        QuoteSource.Yahoo => "Yahoo Finance",
        _ => source.ToString()
    };

    private static readonly CultureInfo Gr = CultureInfo.GetCultureInfo("el-GR");

    public static NewsItem ToItem(QuoteInstrument inst, MarketQuote q, bool greek) =>
        ToItem(inst, q, greek, DateTimeOffset.UtcNow);

    internal static NewsItem ToItem(QuoteInstrument inst, MarketQuote q, bool greek, DateTimeOffset now)
    {
        var price = q.Price.ToString(inst.Source == QuoteSource.Currency && q.Price < 100 ? "0.0000" : q.Price >= 100 ? "#,##0.00" : q.Price >= 1 ? "0.00" : "0.000", Gr);
        var text = $"{price} {inst.Unit}";
        var trend = 0;
        if (q.ChangePercent is { } c)
        {
            trend = c > 0 ? 1 : c < 0 ? -1 : 0;
            var arrow = trend > 0 ? "▲" : trend < 0 ? "▼" : "■";
            text += $"  {arrow} {(c > 0 ? "+" : "")}{c.ToString("0.00", Gr)} %";
            if (q.ChangeFromOpen) text += " " + Loc.T("q.sinceOpen");
        }
        // The 15-minute delay of the free Athens data is explained in the settings (Information), not on every price of the bar.
        if (q.Basis == MarketPriceBasis.FuturesReference)
            text += (now - q.AsOf > TimeSpan.FromMinutes(30) ? " · ⚠ " : " · ") + q.AsOf.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
        else if (inst.Source == QuoteSource.Energy)
            text += (FredEnergyProvider.NeedsDailyAlternative(q, now) || q.ProviderRetained ? "  · ⚠ " : "  · ") +
                Loc.T("q.daily", q.AsOf.ToString("dd/MM/yyyy")) +
                (q.ObservationProvider is "FRED" or "EIA" ? " · " + q.ObservationProvider : " · EIA / FRED");
        else if (inst.Source is QuoteSource.Yahoo or QuoteSource.Metals or QuoteSource.Crypto)
            text += ((inst.Source is QuoteSource.Metals or QuoteSource.Crypto) && now - q.AsOf > TimeSpan.FromMinutes(30)
                ? "  · ⚠ " : "  · ") + q.AsOf.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
        else if (q.Delayed && inst.Source != QuoteSource.Athens)
        {
            text += "  · " + (inst.Source == QuoteSource.Euronext
                ? Loc.T("q.close", q.AsOf.ToString("dd/MM"))
                : Loc.T("q.daily", q.AsOf.ToString("dd/MM")));
        }
        var title = inst.Symbol.Length > 0 && inst.Source is QuoteSource.Athens or QuoteSource.Euronext or QuoteSource.Currency or QuoteSource.Yahoo ? inst.Symbol : inst.DisplayName(greek);
        if (q.Basis == MarketPriceBasis.FuturesReference)
            title = q.Symbol + " · " + (greek == Loc.IsGreek ? Loc.T("widget.futures") : greek ? "Συμβόλαια" : "Futures") + " (Yahoo)";
        // Keep the historical change text but never present it in a current
        // green/red market signal when its observation is stale or retained.
        if (new MarketDisplayQuote(inst, q, false).IsStale(now)) trend = 0;
        return new NewsItem(text, "", title, q.AsOf, Summary: inst.DisplayName(greek), Kind: NewsItemKind.Quote, Trend: trend);
    }
}
