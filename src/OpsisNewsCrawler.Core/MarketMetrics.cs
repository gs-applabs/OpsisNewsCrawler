using System.Globalization;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>One dated closing price from data the program already holds.</summary>
public readonly record struct DatedClose(DateOnly Day, decimal Close);

/// <summary>Annualised volatility of daily returns over a stated number of samples (N26).</summary>
public sealed record Volatility(double AnnualisedPercent, int Returns, DateOnly From, DateOnly To);

/// <summary>The largest fall from a peak to a later trough inside the available series (N27).</summary>
public sealed record Drawdown(double Percent, DateOnly Peak, DateOnly Trough);

public readonly record struct DrawdownObservation(DateOnly Day, decimal Close, DateOnly Peak, double LossPercent);

/// <summary>Two price series over their common days (N24): price return only, no dividends.</summary>
public sealed record Comparison(double SeriesPercent, double BenchmarkPercent, int CommonDays, DateOnly From, DateOnly To);

/// <summary>Observed prices on shared dates, indexed to 100. Price return only.</summary>
public sealed record IndexedPriceLine(string Key,string Label,IReadOnlyList<double> Values);
public sealed record IndexedPriceComparison(IReadOnlyList<DateOnly> Days,IReadOnlyList<IndexedPriceLine> Lines);

/// <summary>One explicitly supplied corporate action on its effective trading
/// date. SplitRatio is new shares per old share. CashDividend is per post-split
/// share in the history's stated currency; no payment-date/calendar inference.</summary>
public sealed record MarketCorporateAction(DateOnly Day,decimal SplitRatio=1m,decimal CashDividend=0m);

/// <summary>Explicitly sourced unadjusted closing prices and corporate actions.
/// The importer attests completeness for the stated interval; the app does not
/// claim independently verified coverage or infer an empty action list.</summary>
public sealed record MarketCorporateHistory
{
    public string InstrumentKey {get;init;}="";
    public string Label {get;init;}="";
    public string Currency {get;init;}="";
    public string Source {get;init;}="";
    public string? SourceUrl {get;init;}
    public string PriceBasis {get;init;}="";
    public bool CompleteCorporateActions {get;init;}
    public DateOnly CoverageStart {get;init;}
    public DateOnly CoverageEnd {get;init;}
    public List<DatedClose> Prices {get;init;}=new();
    public List<MarketCorporateAction> Actions {get;init;}=new();
}

public static class CorporateReturnHistory
{
    public const int MaxHistories=40,MaxPrices=400,MaxActions=400,MaxImportBytes=1_000_000;
    private const decimal MaxValue=1_000_000_000_000m;

    public static bool IsValid(MarketCorporateHistory? h)
    {
        if(h is null||h.PriceBasis!="unadjusted"||!h.CompleteCorporateActions||
            string.IsNullOrWhiteSpace(h.InstrumentKey)||h.InstrumentKey.Length>160||
            string.IsNullOrWhiteSpace(h.Label)||h.Label.Length>160||
            string.IsNullOrWhiteSpace(h.Source)||h.Source.Length>200||
            h.Currency is not {Length:3}||!h.Currency.All(c=>c is >= 'A' and <= 'Z')||
            (h.SourceUrl is {Length:>0}&&(h.SourceUrl.Length>1000||!NetGuard.IsPublicHttpUrl(h.SourceUrl)))||
            h.Prices is null||h.Actions is null||h.Prices.Count is <2 or >MaxPrices||h.Actions.Count>MaxActions||
            h.CoverageStart<new DateOnly(1900,1,1)||h.CoverageEnd> DateOnly.FromDateTime(DateTime.UtcNow)||
            h.CoverageEnd<=h.CoverageStart)return false;
        var parts=h.InstrumentKey.Split('|',3);
        if(parts.Length!=3||!Enum.TryParse<QuoteSource>(parts[0],true,out var source)||
            source is not (QuoteSource.Athens or QuoteSource.Euronext or QuoteSource.Yahoo)||
            string.IsNullOrWhiteSpace(parts[2])||parts[2].Contains('|'))return false;
        var days=new HashSet<DateOnly>();
        DateOnly? previous=null;
        foreach(var p in h.Prices)
        {
            if(p.Close<=0||p.Close>MaxValue||p.Day<h.CoverageStart||p.Day>h.CoverageEnd||
                (previous is { } last&&p.Day<=last)||!days.Add(p.Day))return false;
            previous=p.Day;
        }
        // Coverage endpoints are observed sessions, not inferred dates.
        if(h.Prices[0].Day!=h.CoverageStart||h.Prices[^1].Day!=h.CoverageEnd)return false;
        var actionDays=new HashSet<DateOnly>();
        foreach(var a in h.Actions)
        {
            if(a is null||!days.Contains(a.Day)||a.Day<=h.CoverageStart||
                a.SplitRatio is <0.0001m or >10000m||a.CashDividend<0||a.CashDividend>MaxValue||
                (a.SplitRatio==1m&&a.CashDividend==0m)||!actionDays.Add(a.Day))return false;
        }
        return true;
    }

    public static MarketCorporateHistory Read(string path)
    {
        var options=new JsonSerializerOptions{MaxDepth=20,PropertyNameCaseInsensitive=true};
        var root=BoundedLocalFile.ReadJson<JsonElement>(path,MaxImportBytes,options);
        static Dictionary<string,JsonElement> Fields(JsonElement node)
        {
            if(node.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("Expected a JSON object.");
            var fields=new Dictionary<string,JsonElement>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in node.EnumerateObject())
                if(!fields.TryAdd(p.Name,p.Value))throw new InvalidDataException("Conflicting JSON fields.");
            return fields;
        }
        var fields=Fields(root);
        // An omitted action array cannot be interpreted as a complete
        // assertion that no corporate actions occurred.
        foreach(var (name,required) in new[]{
            ("Prices",new[]{"Day","Close"}),("Actions",new[]{"Day","SplitRatio","CashDividend"})})
        {
            if(!fields.TryGetValue(name,out var list)||list.ValueKind!=JsonValueKind.Array)
                throw new InvalidDataException("Missing explicit "+name+" array.");
            if(list.GetArrayLength()>(name=="Prices"?MaxPrices:MaxActions))
                throw new InvalidDataException("Corporate history exceeds item limit.");
            foreach(var row in list.EnumerateArray())
            {
                var values=Fields(row);
                if(required.Any(key=>!values.ContainsKey(key)))
                    throw new InvalidDataException("Missing explicit corporate history field.");
            }
        }
        var history=root.Deserialize<MarketCorporateHistory>(options);
        if(!IsValid(history))throw new InvalidDataException("Invalid unadjusted history or corporate-action coverage.");
        if(Indexed(history!,true) is null||Indexed(history!,false) is null)
            throw new InvalidDataException("Corporate-action index cannot be calculated.");
        return history!;
    }

    public static List<MarketCorporateHistory> Normalize(IEnumerable<MarketCorporateHistory>? histories)=>
        (histories??Array.Empty<MarketCorporateHistory>()).Where(IsValid)
            .GroupBy(h=>h.InstrumentKey,StringComparer.OrdinalIgnoreCase).Select(g=>g.Last())
            .Take(MaxHistories).ToList();

    /// <summary>Start at 100 on the first observed close. On each later date,
    /// price-only factor = split × close / prior close; gross total-return
    /// factor = split × (close + cash per post-split share) / prior close.
    /// This models gross dividend reinvestment at that session's close, not
    /// personal cash flows, taxes, fees, FX, or dividend payment dates.</summary>
    public static IReadOnlyList<DatedClose>? Indexed(MarketCorporateHistory h,bool includeDividends)
    {
        if(!IsValid(h))return null;
        var actions=h.Actions.ToDictionary(a=>a.Day);
        var values=new List<DatedClose>{new(h.Prices[0].Day,100m)};
        decimal index=100m;
        try
        {
            for(int i=1;i<h.Prices.Count;i++)
            {
                var point=h.Prices[i];
                actions.TryGetValue(point.Day,out var action);
                decimal ratio=action?.SplitRatio??1m;
                decimal cash=includeDividends?(action?.CashDividend??0m):0m;
                index*=ratio*(point.Close+cash)/h.Prices[i-1].Close;
                if(index<=0)return null;
                values.Add(new DatedClose(point.Day,index));
            }
        }
        catch(OverflowException){return null;}
        return values;
    }
}

/// <summary>A holding's weight inside its own currency (N25); different currencies are never added together.</summary>
public sealed record AllocationRow(string Name, string Currency, decimal Value, double PercentOfCurrency);

public sealed record AllocationResult(IReadOnlyList<AllocationRow> Rows, int Valued, int Unvalued);

/// <summary>A portfolio value at a moment, and money moved in (+) or out (-) at that moment, before the value was taken.</summary>
public sealed record ValuationPoint(DateOnly Day, decimal Value, decimal ExternalFlow = 0);

/// <summary>
/// Financial measures (N21, N24-N28) from existing prices and ledger data. Every measure returns null when the data cannot support it: nothing is
/// invented, interpolated or converted between currencies, and none of this is investment advice.
/// </summary>
public static class MarketMetrics
{
    public const int MinSamples = 20;
    private static readonly string[] DayFormats = ["yyyyMMdd", "yyyy-MM-dd"];

    /// <summary>The closes of a candle list, oldest first; rows with a bad day or a non-positive close are left out, the last row of a day wins.</summary>
    public static IReadOnlyList<DatedClose> Series(IEnumerable<Candle> candles,bool rejectConflictingDays=false)
    {
        ArgumentNullException.ThrowIfNull(candles);
        var byDay=new SortedDictionary<DateOnly,decimal>();
        var conflicts=new HashSet<DateOnly>();
        var today=DateOnly.FromDateTime(DateTime.UtcNow);
        foreach(var c in candles)
        {
            if(c.Close<=0||!DateOnly.TryParseExact(c.Day,DayFormats,CultureInfo.InvariantCulture,DateTimeStyles.None,out var day))continue;
            if(rejectConflictingDays&&(day>today||day==DateOnly.MinValue))continue;
            if(rejectConflictingDays&&byDay.TryGetValue(day,out var existing)&&existing!=c.Close)conflicts.Add(day);
            byDay[day]=c.Close;
        }
        return byDay.Where(p=>!conflicts.Contains(p.Key)).Select(p=>new DatedClose(p.Key,p.Value)).ToArray();
    }

    public static Volatility? AnnualisedVolatility(IReadOnlyList<DatedClose> series, int minSamples = MinSamples)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.Count < Math.Max(2, minSamples) + 1) return null;
        var returns = new List<double>(series.Count - 1);
        for (var i = 1; i < series.Count; i++) returns.Add(Math.Log((double)(series[i].Close / series[i - 1].Close)));
        var mean = returns.Average();
        var variance = returns.Sum(r => (r - mean) * (r - mean)) / (returns.Count - 1);
        return new Volatility(Math.Round(Math.Sqrt(variance) * Math.Sqrt(252) * 100, 2), returns.Count, series[0].Day, series[^1].Day);
    }

    public static IReadOnlyList<DrawdownObservation> DrawdownPath(IReadOnlyList<DatedClose> series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if(series.Count<2)return Array.Empty<DrawdownObservation>();
        var result=new DrawdownObservation[series.Count];
        var peak=series[0];
        for(int i=0;i<series.Count;i++)
        {
            var point=series[i];
            if(point.Close<=0||(i>0&&point.Day<=series[i-1].Day))return Array.Empty<DrawdownObservation>();
            if(point.Close>peak.Close)peak=point;
            result[i]=new(point.Day,point.Close,peak.Day,(double)((peak.Close-point.Close)/peak.Close)*100);
        }
        return Array.AsReadOnly(result);
    }

    public static Drawdown? MaxDrawdown(IReadOnlyList<DatedClose> series)
    {
        var path=DrawdownPath(series);
        if(path.Count==0)return null;
        var worst=path.MaxBy(p=>p.LossPercent);
        return new Drawdown(Math.Round(worst.LossPercent,2),worst.Peak,worst.Day);
    }

    public static Comparison? Compare(IReadOnlyList<DatedClose> series, IReadOnlyList<DatedClose> benchmark)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(benchmark);
        var other = benchmark.ToDictionary(b => b.Day, b => b.Close);
        var common = series.Where(s => other.ContainsKey(s.Day)).OrderBy(s => s.Day).ToList();
        if (common.Count < 2) return null;
        var first = common[0];
        var last = common[^1];
        double Percent(decimal from, decimal to) => Math.Round((double)((to - from) / from) * 100, 2);
        return new Comparison(Percent(first.Close, last.Close), Percent(other[first.Day], other[last.Day]), common.Count, first.Day, last.Day);
    }

    public static IndexedPriceComparison? CompareAligned(
        IEnumerable<(string Key,string Label,IReadOnlyList<DatedClose> Prices)> selected,int? calendarDays=null)
    {
        var instruments=selected.Where(x=>!string.IsNullOrWhiteSpace(x.Key))
            .GroupBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).Take(6).ToArray();
        if(instruments.Length is <2 or >5)return null;
        var data=instruments.Select(x=>x.Prices.Where(p=>p.Close>0)
            .GroupBy(p=>p.Day).Where(g=>g.Select(p=>p.Close).Distinct().Count()==1)
            .ToDictionary(g=>g.Key,g=>g.First().Close)).ToArray();
        var dates=data[0].Keys.ToHashSet();
        foreach(var series in data.Skip(1))dates.IntersectWith(series.Keys);
        var common=dates.OrderBy(d=>d).ToArray();
        if(common.Length<2)return null;
        if(calendarDays is >0)
        {
            int earliest=common[^1].DayNumber-Math.Clamp(calendarDays.Value,2,36500)+1;
            common=common.Where(d=>d.DayNumber>=earliest).ToArray();
        }
        if(common.Length<2)return null;
        var lines=instruments.Select((x,i)=>new IndexedPriceLine(x.Key,x.Label,
            common.Select(d=>(double)data[i][d]/(double)data[i][common[0]]*100d).ToArray())).ToArray();
        return new IndexedPriceComparison(common,lines);
    }

    public static AllocationResult Allocation(IEnumerable<(string Name, string Currency, decimal? Value)> holdings)
    {
        ArgumentNullException.ThrowIfNull(holdings);
        var all = holdings.ToList();
        var valued = all.Where(h => h.Value is > 0 && !string.IsNullOrWhiteSpace(h.Currency)).ToList();
        var totals = valued.GroupBy(h => h.Currency.Trim().ToUpperInvariant()).ToDictionary(g => g.Key, g => g.Sum(x => x.Value!.Value));
        var rows = valued.Select(h =>
        {
            var currency = h.Currency.Trim().ToUpperInvariant();
            return new AllocationRow(h.Name, currency, h.Value!.Value, Math.Round((double)(h.Value.Value / totals[currency]) * 100, 2));
        }).OrderBy(r => r.Currency).ThenByDescending(r => r.Value).ToArray();
        return new AllocationResult(rows, valued.Count, all.Count - valued.Count);
    }

    /// <summary>End-of-session ledger valuation points, using recorded trade dates
    /// and actual recorded cash flows. A split is accepted only with matching
    /// explicitly imported unadjusted price history and corporate-action ratio.
    /// No corporate calendar dividend is assumed to have been paid to this account.</summary>
    public static IReadOnlyList<ValuationPoint>? LedgerValuations(IEnumerable<PortfolioTransaction> transactions,
        IReadOnlyList<DatedClose> series,MarketCorporateHistory? corporate=null)
    {
        ArgumentNullException.ThrowIfNull(transactions);
        ArgumentNullException.ThrowIfNull(series);
        var trades=transactions.OrderBy(t=>t.When).ToArray();
        if(trades.Length==0)return null;
        static DateOnly TradeDay(PortfolioTransaction t)=>DateOnly.FromDateTime(t.When.DateTime);
        try
        {
            // Validate every intermediate position, one instrument/currency,
            // action enum, units, fees and sale before a subsequent same-day buy.
            _=PortfolioLedger.Calculate(trades);
            if(corporate is not null)
            {
                if(!CorporateReturnHistory.IsValid(corporate)||
                    !string.Equals(corporate.InstrumentKey,trades[0].InstrumentKey.Trim(),StringComparison.OrdinalIgnoreCase)||
                    !string.Equals(corporate.Currency,PortfolioLedger.NormalizeCurrency(trades[0].Currency),StringComparison.Ordinal))return null;
                series=corporate.Prices;
            }
            else if(trades.Any(t=>t.Action==PortfolioAction.Split))return null;
            if(series.Count==0)return null;
            var close=new Dictionary<DateOnly,decimal>();
            DateOnly? previous=null;
            foreach(var p in series)
            {
                if(p.Close<=0||(previous is { } last&&p.Day<=last)||!close.TryAdd(p.Day,p.Close))return null;
                previous=p.Day;
            }
            var dated=trades.Select(t=>(Day:TradeDay(t),Trade:t)).ToArray();
            for(int i=0;i<dated.Length;i++)
                if(!close.ContainsKey(dated[i].Day)||(i>0&&dated[i].Day<dated[i-1].Day))return null;
            var tradeDays=dated.GroupBy(x=>x.Day).ToDictionary(g=>g.Key,g=>g.Select(x=>x.Trade).ToArray());
            var splitDays=(corporate?.Actions??new List<MarketCorporateAction>())
                .Where(x=>x.SplitRatio!=1m).ToDictionary(x=>x.Day,x=>x.SplitRatio);
            var points=new List<ValuationPoint>();
            decimal units=0m;
            var first=dated[0].Day;
            foreach(var p in series.Where(x=>x.Day>=first))
            {
                tradeDays.TryGetValue(p.Day,out var daily);
                daily??=Array.Empty<PortfolioTransaction>();
                var expected=splitDays.GetValueOrDefault(p.Day,1m);
                var actual=daily.Where(t=>t.Action==PortfolioAction.Split).ToArray();
                // For a holding carried into an effective split session, require
                // the recorded split. If no units were held at the start, an
                // acquisition on that date is already on the post-split basis.
                if(units>0&&expected!=1m)
                {
                    if(actual.Length!=1||actual[0].Units!=expected)return null;
                }
                else if(actual.Length!=0)return null;
                decimal flow=0;
                foreach(var t in daily)
                {
                    switch(t.Action)
                    {
                        case PortfolioAction.Buy:units+=t.Units;flow+=t.Units*t.UnitPrice+t.Fees;break;
                        case PortfolioAction.Sell:units-=t.Units;flow-=t.Units*t.UnitPrice-t.Fees;break;
                        case PortfolioAction.Dividend:flow-=t.Units*t.UnitPrice-t.Fees;break;
                        case PortfolioAction.Split:units*=t.Units;break;
                        default:return null;
                    }
                    if(units<0)return null;
                }
                // Value every cash-flow/split day and the last observed session.
                // Intermediate prices without cash flows need no synthetic point.
                if(daily.Length>0||p.Day==series[^1].Day)
                    points.Add(new ValuationPoint(p.Day,units*p.Close,flow));
            }
            return points;
        }
        catch(Exception ex) when(ex is OverflowException or ArgumentException or InvalidOperationException)
        {return null;}
    }

    /// <summary>
    /// Time-weighted return (N28): the product of the sub-period returns between consecutive valuations, where each point carries the flow made at that
    /// moment (the value includes it). Null when there are fewer than two points, a start value is not positive, or the points are not in day order:
    /// a flow without a valuation cannot be handled, so missing data means no number.
    /// </summary>
    public static double? TimeWeightedReturnPercent(IReadOnlyList<ValuationPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count < 2) return null;
        double growth=1;
        try
        {
            for(int i=1;i<points.Count;i++)
            {
                var previous=points[i-1];var now=points[i];
                if(now.Day<=previous.Day||previous.Value<=0||now.Value<0)return null;
                // End-of-session flow approximation, not an intraday valuation.
                var end=now.Value-now.ExternalFlow;
                if(end<0)return null;
                growth*=(double)end/(double)previous.Value;
                if(!double.IsFinite(growth))return null;
            }
            var result=(growth-1)*100;
            return double.IsFinite(result)?Math.Round(result,2):null;
        }
        catch(OverflowException){return null;}
    }
}
