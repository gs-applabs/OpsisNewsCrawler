using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>Session-only estimated date for personal viewing. This is intentionally not an EconomicEvent,
/// and must not enter the persisted calendar, exports, feeds or news archive.</summary>
public sealed record PersonalEarningsEstimate(string Ticker, DateOnly EstimatedDate);

public static partial class EconomicCalendar
{
    public const string PersonalEarningsDataset = "https://xoomar.com/markets/earnings";
    public const string PersonalEarningsTerms = "https://xoomar.com/terms";
    public const int PersonalEarningsLimit = 100;

    /// <summary>One keyless request for a local personal-use preview. Estimates are not confirmed announcements.
    /// No persistence, pagination, sharing, retries or credential fallback.</summary>
    public static async Task<IReadOnlyList<PersonalEarningsEstimate>> FetchPersonalEarningsAsync(DateOnly from,
        CancellationToken ct = default, HttpMessageHandler? handler = null)
    {
        var to = from.AddDays(14);
        var url = "https://xoomar.com/api/markets/earnings?from=" + from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            + "&to=" + to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "&status=estimated&limit=100";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var http = CreateDataClient(handler);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        using var response = await http.GetAsync(url, deadline.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false);
        if (bytes.Length > 1_000_000) throw new InvalidDataException("Earnings response exceeds limit.");
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 24 });
        var root = doc.RootElement;
        static string Read(JsonElement e, string key) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? "" : "";
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("data", out var rows) || rows.ValueKind != JsonValueKind.Array ||
            rows.GetArrayLength() > PersonalEarningsLimit ||
            string.IsNullOrWhiteSpace(Read(root,"attribution")) && (!root.TryGetProperty("attribution",out var credit) || credit.ValueKind != JsonValueKind.Object) ||
            string.IsNullOrWhiteSpace(Read(root,"license")) && (!root.TryGetProperty("license",out var licence) || licence.ValueKind != JsonValueKind.Object))
            throw new InvalidDataException("Unexpected earnings envelope or missing rights metadata.");
        var result = new HashSet<PersonalEarningsEstimate>();
        foreach (var row in rows.EnumerateArray())
        {
            if (Read(row, "status") != "estimated") continue;
            var ticker = Read(row, "ticker").Trim().ToUpperInvariant();
            if (ticker.Length is < 1 or > 32 || !ticker.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')) continue;
            if (!DateOnly.TryParseExact(Read(row,"date"),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date) ||
                date < from || date > to) continue;
            result.Add(new(ticker,date));
        }
        ct.ThrowIfCancellationRequested();
        if (rows.GetArrayLength()>0 && result.Count==0) throw new InvalidDataException("No valid estimated dates in nonempty response.");
        return result.OrderBy(x=>x.EstimatedDate).ThenBy(x=>x.Ticker,StringComparer.Ordinal).ToArray();
    }

    public const string FreeDividendEndpoint = "https://smarterdividends.com/api/v1/ex-dividend/";
    private const string DividendSource = "SmarterDividends";

    /// <summary>One explicitly requested calendar day, public free JSON endpoint, no credentials or redirects.</summary>
    public static async Task<IReadOnlyList<EconomicEvent>> FetchFreeDividendsAsync(DateOnly date,
        CancellationToken ct = default, HttpMessageHandler? handler = null)
    {
        var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var http = CreateDataClient(handler);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        using var response = await http.GetAsync(FreeDividendEndpoint + day, deadline.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode(); // no retries or attempts to bypass access limits
        var bytes = await response.Content.ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false);
        if (bytes.Length > 1_000_000) throw new InvalidDataException("Dividend response exceeds limit.");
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
            if (DateOnly.TryParseExact(Read(row, "pay_date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var pay) && pay >= date)
                entries.Add(Entry("dividend-pay", pay, "payment"));
        }
        ct.ThrowIfCancellationRequested();
        return Merge(Array.Empty<EconomicEvent>(), entries);
    }
}
