namespace OpsisNewsCrawler.Core;

/// <summary>One responsible schedule for optional market data adapters (including Yahoo/yfinance feeds).</summary>
public static class FinanceSourcePolicy
{
    public static readonly TimeSpan MinimumQuoteInterval=TimeSpan.FromMinutes(15);

    public static bool MayPoll(bool optedIn, bool providerBlocked, DateTimeOffset now,
        DateTimeOffset? lastRequested)
    {
        if(!optedIn||providerBlocked)return false;
        return lastRequested is null || now-lastRequested.Value>=MinimumQuoteInterval;
    }

    // Reserve the existing per-instrument cache entry before any HTTP request, not
    // after a successful response. Retain the last known quote on failure.
    internal static bool TryReserveQuote(
        System.Collections.Concurrent.ConcurrentDictionary<string, (MarketQuote? Quote, DateTimeOffset At)> cache,
        string code, DateTimeOffset now, TimeSpan? minimumInterval = null)
    {
        var interval = minimumInterval ?? MinimumQuoteInterval;
        while (true)
        {
            if (!cache.TryGetValue(code, out var previous))
            {
                if (cache.TryAdd(code, (null, now))) return true;
                continue;
            }
            if (now - previous.At < interval) return false;
            if (cache.TryUpdate(code, (previous.Quote, now), previous)) return true;
        }
    }

    public static string Describe(string provider, bool delayed, DateTimeOffset? quotedAt)
        => $"{provider} · {(delayed ? "delayed/reference" : "reported live")} · "+
           (quotedAt?.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'")??"unknown timestamp");
}
