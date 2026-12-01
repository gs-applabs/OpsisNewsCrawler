using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

namespace OpsisNewsCrawler.Core;

public static partial class EconomicCalendar
{
    private const string CorporateEndpoint = "https://www.alphavantage.co/query";
    private const string CorporateSource = "Alpha Vantage";
    private const string CorporateSourcePage = "https://www.alphavantage.co/documentation/";

    /// <summary>One opt-in request for one exact symbol. Never persist or include the key in returned records.</summary>
    public static async Task<IReadOnlyList<EconomicEvent>> FetchCorporateCalendarAsync(string symbol, string apiKey,
        bool dividends, CancellationToken ct = default, HttpMessageHandler? handler = null)
    {
        symbol = (symbol ?? "").Trim().ToUpperInvariant();
        if (symbol.Length is < 1 or > 32 || !symbol.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-'))
            throw new ArgumentException("Invalid stock symbol.");
        apiKey = (apiKey ?? "").Trim();
        if (apiKey.Length is < 1 or > 128 || !apiKey.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new ArgumentException("Invalid API key format.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var http = CreateDataClient(handler);
        http.DefaultRequestHeaders.Accept.ParseAdd(dividends ? "application/json" : "text/csv, text/plain;q=0.9, application/octet-stream;q=0.8");
        var url = CorporateEndpoint + "?function=" + (dividends ? "DIVIDENDS" : "EARNINGS_CALENDAR") +
            "&symbol=" + Uri.EscapeDataString(symbol) + (dividends ? "" : "&horizon=3month") + "&apikey=" + Uri.EscapeDataString(apiKey);
        try
        {
            using var response = await http.GetAsync(url, deadline.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new InvalidDataException("Corporate data request failed.");
            var bytes = await response.Content.ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false);
            if (bytes.Length > 1_000_000) throw new InvalidDataException("Corporate data exceeds limit.");
            using var reader = new StreamReader(new MemoryStream(bytes, writable: false));
            var text = reader.ReadToEnd();
            // The adapter only persists whitelisted numeric/date/currency fields and fixed source labels.
            // Reject a provider response that echoes the supplied credential, rather than storing it.
            if (text.Contains(apiKey, StringComparison.Ordinal) && apiKey.Length >= 8)
                throw new InvalidDataException("Corporate provider response contains unexpected credential data.");
            var events = dividends ? ParseCorporateDividends(text, symbol) : ParseCorporateEarnings(text, symbol);
            ct.ThrowIfCancellationRequested();
            return events;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or MalformedLineException or IOException)
        {
            // Do not surface exception/response text or request URLs that might contain credentials.
            throw new InvalidDataException("Corporate provider response could not be read.");
        }
    }

    private static bool CorporateDay(string? text, out DateOnly day) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);

    private static string? CorporateNumber(string? text) =>
        decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value.ToString(CultureInfo.InvariantCulture) : null;

    private static EconomicEvent CorporateEntry(string symbol, string category, DateOnly day, string identity, string title,
        string? actual = null, string? forecast = null, string? unit = null, string? period = null)
    {
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            Encoding.UTF8.GetBytes(symbol + "|" + category + "|" + identity))).ToLowerInvariant();
        return new EconomicEvent("av-" + hash, title, "—",
            new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), CorporateSource, CorporateSourcePage,
            Actual: actual, Forecast: forecast)
        { Category = category, ScheduledDate = day, Unit = unit, Period = period };
    }

    private static IReadOnlyList<EconomicEvent> ParseCorporateEarnings(string text, string symbol)
    {
        using var csv = new TextFieldParser(new StringReader(text)) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = true };
        csv.SetDelimiters(",");
        var header = csv.ReadFields() ?? Array.Empty<string>();
        var required = new[] { "symbol", "reportDate", "fiscalDateEnding", "estimate", "currency" };
        if (header.Length > 32 || required.Any(c => header.Count(h => h.Equals(c, StringComparison.OrdinalIgnoreCase)) != 1))
            throw new InvalidDataException("Unexpected corporate earnings format or provider limit.");
        var columns = required.ToDictionary(c => c, c => Array.FindIndex(header, h => h.Equals(c, StringComparison.OrdinalIgnoreCase)));
        var events = new List<EconomicEvent>();
        var count = 0;
        while (!csv.EndOfData)
        {
            if (++count > 2000) throw new InvalidDataException("Too many corporate rows.");
            var row = csv.ReadFields();
            if (row is null || row.Length != header.Length) continue;
            string Cell(string field) => row[columns[field]];
            if (!Cell("symbol").Equals(symbol, StringComparison.OrdinalIgnoreCase) ||
                !CorporateDay(Cell("reportDate"), out var report) || !CorporateDay(Cell("fiscalDateEnding"), out var fiscal)) continue;
            var currency = Cell("currency").ToUpperInvariant();
            var unit = currency.Length == 3 && currency.All(char.IsAsciiLetter) ? currency + "/share" : null;
            var period = fiscal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            events.Add(CorporateEntry(symbol, "results", report, period, symbol + " — expected earnings (date estimate)",
                forecast: CorporateNumber(Cell("estimate")), unit: unit, period: period));
        }
        return Merge(Array.Empty<EconomicEvent>(), events);
    }

    private static IReadOnlyList<EconomicEvent> ParseCorporateDividends(string text, string symbol)
    {
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 24 });
        var root = document.RootElement;
        static string Read(JsonElement e, string key) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString() ?? "" : "";
        if (!Read(root, "symbol").Equals(symbol, StringComparison.OrdinalIgnoreCase) ||
            !root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() > 2000)
            throw new InvalidDataException("Unexpected dividend format or provider limit.");
        var events = new List<EconomicEvent>();
        foreach (var row in data.EnumerateArray())
        {
            if (!CorporateDay(Read(row, "ex_dividend_date"), out var exDate)) continue;
            var identity = exDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var amount = CorporateNumber(Read(row, "amount"));
            if (amount is not null && amount.StartsWith('-')) amount = null;
            // Do not guess currency. The provider may supply amount without currency.
            var currency = Read(row, "currency").ToUpperInvariant();
            var unit = currency.Length == 3 && currency.All(char.IsAsciiLetter) ? currency + "/share" : null;
            events.Add(CorporateEntry(symbol, "dividend-ex", exDate, identity, symbol + " — dividend ex-date", actual: amount, unit: unit));
            if (CorporateDay(Read(row, "payment_date"), out var pay) && pay >= exDate)
                events.Add(CorporateEntry(symbol, "dividend-pay", pay, identity, symbol + " — dividend payment", actual: amount, unit: unit));
        }
        return Merge(Array.Empty<EconomicEvent>(), events);
    }
}
