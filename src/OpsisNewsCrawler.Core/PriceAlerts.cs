using System.Text.Json.Serialization;

namespace OpsisNewsCrawler.Core;

/// <summary>"Tell me when this price goes above / below a limit." Shown on the bar like a breaking headline.</summary>
public sealed class PriceAlert
{
    public QuoteSource Source { get; set; }
    /// <summary>Instrument code (ISIN, symbol or series id), as in the watch list.</summary>
    public string Code { get; set; } = "";
    public string Market { get; set; } = "";
    /// <summary>Text shown in the settings list and in the alert (usually the symbol).</summary>
    public string Label { get; set; } = "";
    public bool Above { get; set; } = true;
    /// <summary>price (legacy) or changePercent (day-over-day, from source when available).</summary>
    public string Metric { get; set; } = "price";
    public decimal Threshold { get; set; }
    public bool Enabled { get; set; } = true;
    /// <summary>Optional re-arm margin in price units or percentage points.</summary>
    public decimal RearmMargin { get; set; }
    /// <summary>Optional maximum observation age in minutes; zero keeps legacy behavior.</summary>
    public int MaxAgeMinutes { get; set; }

    /// <summary>True while the limit is passed and the alert was already shown; re-arms when the price comes back. Not saved.</summary>
    [JsonIgnore]
    public bool Fired { get; set; }

    // Session-local high-water mark: a delayed older provider response cannot re-arm or fire a rule.
    [JsonIgnore]
    public DateTimeOffset? LastObservationAt { get; set; }

    // Remember the accepted value too: a conflicting provider correction at
    // the same timestamp must not flip the latch on a later refresh.
    [JsonIgnore]
    public decimal? LastObservationValue { get; set; }

    public PriceAlert Clone() => new()
    {
        Source = Source, Code = Code, Market = Market, Label = Label, Above = Above, Threshold = Threshold,
        Enabled = Enabled, Fired = Fired, Metric = Metric, RearmMargin = RearmMargin, MaxAgeMinutes = MaxAgeMinutes, LastObservationAt = LastObservationAt, LastObservationValue = LastObservationValue
    };

    public bool Matches(QuoteInstrument instrument) =>
        Source == instrument.Source
        && string.Equals(Code, instrument.Code, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Market ?? "", instrument.Market ?? "", StringComparison.OrdinalIgnoreCase);
}

public static class PriceAlertCheck
{
    /// <summary>
    /// The alerts whose limit has just been passed (each one is returned once, until the price goes back).
    /// Updates <see cref="PriceAlert.Fired"/>.
    /// </summary>
    public static List<(PriceAlert Alert, MarketQuote Quote)> Evaluate(
        IEnumerable<PriceAlert> alerts, IReadOnlyList<(QuoteInstrument Instrument, MarketQuote Quote)> prices)
    {
        var hits = new List<(PriceAlert, MarketQuote)>();
        var now = DateTimeOffset.UtcNow;
        foreach (var alert in alerts)
        {
            if (!alert.Enabled || alert.Metric is not ("price" or "changePercent") || (alert.Metric == "changePercent" ? alert.Threshold is < -100 or > 100 : alert.Threshold <= 0)) continue;
            MarketQuote? quote = null;
            bool ambiguous = false;
            foreach (var (instrument, candidate) in prices)
            {
                if (!alert.Matches(instrument) || candidate.Basis == MarketPriceBasis.FuturesReference) continue;
                if (alert.Metric == "changePercent" && candidate.ChangeFromOpen) continue; // not a day-over-day change
                // Implausible future observations are never eligible, including
                // legacy alerts with no configured maximum observation age.
                if (candidate.AsOf > now.AddMinutes(5)) continue;
                // Old energy observations are useful as dated history, but must not trigger a new urgent price alert.
                if (instrument.Source == QuoteSource.Energy && FredEnergyProvider.NeedsDailyAlternative(candidate, now)) continue;
                if ((instrument.Source is QuoteSource.Metals or QuoteSource.Crypto) && now - candidate.AsOf > TimeSpan.FromMinutes(30)) continue;
                if (quote is null || candidate.AsOf > quote.AsOf) { quote = candidate; ambiguous = false; }
                else if (candidate.AsOf == quote.AsOf &&
                    (alert.Metric == "changePercent" ? candidate.ChangePercent != quote.ChangePercent : candidate.Price != quote.Price))
                    ambiguous = true;
            }
            // Never use an older observation or an arbitrary equal-time conflict
            // to fire or re-arm a rule.
            if (quote is null || ambiguous) continue;
            if (alert.MaxAgeMinutes > 0 &&
                now - quote.AsOf > TimeSpan.FromMinutes(Math.Clamp(alert.MaxAgeMinutes, 1, 10080))) continue;

            var observed = alert.Metric == "changePercent" ? quote.ChangePercent : quote.Price;
            if (observed is null) continue; // missing data must not re-arm an already fired rule
            if (alert.Metric != "changePercent" && observed.Value <= 0) continue; // a zero or negative price is bad data: it must neither fire a "below" rule nor re-arm one
            if (alert.LastObservationAt is DateTimeOffset previous && quote.AsOf < previous) continue;
            if (alert.LastObservationAt == quote.AsOf &&
                alert.LastObservationValue is decimal priorValue && priorValue != observed.Value) continue;
            alert.LastObservationAt = quote.AsOf;
            alert.LastObservationValue = observed.Value;
            var passed = alert.Above ? observed.Value >= alert.Threshold : observed.Value <= alert.Threshold;
            if (passed && !alert.Fired)
            {
                alert.Fired = true;
                hits.Add((alert, quote));
            }
            else if (!passed)
            {
                var margin = Math.Clamp(alert.RearmMargin, 0m, 1_000_000m);
                // The distance is positive here; preserve decimal precision even
                // for large quotes. Overflow means it exceeds every allowed margin.
                bool farEnough;
                try { farEnough = (alert.Above ? alert.Threshold - observed.Value : observed.Value - alert.Threshold) >= margin; }
                catch (OverflowException) { farEnough = true; }
                if (farEnough) alert.Fired = false;
            }
        }
        return hits;
    }
}
