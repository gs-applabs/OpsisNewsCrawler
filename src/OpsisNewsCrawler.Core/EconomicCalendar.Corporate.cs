using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

public static partial class EconomicCalendar
{
    public const string FreeDividendEndpoint = "https://smarterdividends.com/api/v1/ex-dividend/";
    private const string DividendSource = "SmarterDividends";

    // Documented keyless single-day API window, measured against UTC.
    public const int FreeDividendPastDays = 7, FreeDividendFutureDays = 30;
    public static bool IsFreeDividendDate(DateOnly date, DateOnly utcToday)
    {
        var offset = date.DayNumber - utcToday.DayNumber;
        return offset >= -FreeDividendPastDays && offset <= FreeDividendFutureDays;
    }

    /// <summary>One explicitly requested calendar day, public free JSON endpoint, no credentials or redirects.</summary>
    public static Task<IReadOnlyList<EconomicEvent>> FetchFreeDividendsAsync(DateOnly date,
        CancellationToken ct = default, HttpMessageHandler? handler = null)
        => FetchFreeDividendsAsync(date, DateOnly.FromDateTime(DateTime.UtcNow), ct, handler);

    // Explicit clock only for deterministic internal testing; the public entry
    // always uses UTC today, regardless of which caller or handler is used.
    internal static async Task<IReadOnlyList<EconomicEvent>> FetchFreeDividendsAsync(DateOnly date, DateOnly utcToday,
        CancellationToken ct = default, HttpMessageHandler? handler = null)
    {
        ct.ThrowIfCancellationRequested();
        if (!IsFreeDividendDate(date, utcToday))
            throw new ArgumentOutOfRangeException(nameof(date), "Date outside the free dividend window.");
        var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var http = CreateDataClient(handler);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        using var response = await http.GetAsync(FreeDividendEndpoint + day, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode(); // no retries or attempts to bypass access limits
        var bytes = await DownloadPolicy.ReadLimitedBytesAsync(response.Content, 1_000_000, deadline.Token).ConfigureAwait(false)
            ?? throw new InvalidDataException("Dividend response exceeds limit.");
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 24 });
        var root = document.RootElement;
        static string Read(JsonElement e, string key) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString() ?? "" : "";
        if (Read(root, "ex_date") != day || !root.TryGetProperty("dividends", out var rows) ||
            rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 2000)
            throw new InvalidDataException("Unexpected public dividend format.");
        if (!root.TryGetProperty("count", out var count) || count.ValueKind != JsonValueKind.Number ||
            !count.TryGetInt32(out var declaredCount) || declaredCount != rows.GetArrayLength())
            throw new InvalidDataException("Incomplete public dividend response.");
        var sourceUrl = "https://smarterdividends.com/ex-dividend-dates/" + day;
        var entries = new List<EconomicEvent>();
        var declared = new Dictionary<(string Symbol,bool Special),(decimal Amount,string? Unit,DateOnly? Pay)>();
        foreach (var row in rows.EnumerateArray())
        {
            if (Read(row, "status") != "declared") continue;
            var symbol = Read(row, "symbol").Trim().ToUpperInvariant();
            if (symbol.Length is < 1 or > 32 || !symbol.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')) continue;
            if (!row.TryGetProperty("amount", out var amount) || amount.ValueKind != JsonValueKind.Number ||
                !amount.TryGetDecimal(out var value) || value <= 0) continue;
            var special = row.TryGetProperty("special", out var flag) && flag.ValueKind == JsonValueKind.True;
            var currency = Read(row, "currency").ToUpperInvariant();
            // The endpoint may omit currency. Do not invent a currency for ADRs or foreign distributions.
            var unit = currency.Length == 3 && currency.All(char.IsAsciiLetter) ? currency + "/share" : null;
            DateOnly? payment=DateOnly.TryParseExact(Read(row,"pay_date"),"yyyy-MM-dd",CultureInfo.InvariantCulture,
                DateTimeStyles.None,out var pay)&&pay>=date?pay:null;
            var identity=(symbol,special);
            var observation=(value,unit,payment);
            if(declared.TryGetValue(identity,out var prior))
            {
                if(prior!=observation)throw new InvalidDataException("Conflicting public dividend declarations.");
                continue;
            }
            declared.Add(identity,observation);
            EconomicEvent Entry(string category, DateOnly at, string suffix)
            {
                var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    Encoding.UTF8.GetBytes(symbol + "|" + day + "|" + special + "|" + category))).ToLowerInvariant();
                return new EconomicEvent("sd-" + hash, symbol + (special ? " — special dividend " : " — dividend ") + suffix,
                    "US", new DateTimeOffset(at.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), DividendSource, sourceUrl,
                    Actual: value.ToString(CultureInfo.InvariantCulture))
                { Category = category, ScheduledDate = at, Unit = unit };
            }
            entries.Add(Entry("dividend-ex", date, "ex-date"));
            if (payment is {} payDate)
                entries.Add(Entry("dividend-pay", payDate, "payment"));
        }
        ct.ThrowIfCancellationRequested();
        return Merge(Array.Empty<EconomicEvent>(), entries);
    }
}
