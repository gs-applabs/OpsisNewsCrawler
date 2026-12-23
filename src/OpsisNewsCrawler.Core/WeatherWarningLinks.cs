namespace OpsisNewsCrawler.Core;

/// <summary>Fixed public hazard-map endpoints. Never probe arbitrary RSS links.
/// A generated forecast warning is not an official published article.</summary>
public static class WeatherWarningLinks
{
    public const string Primary = "https://www.meteo.gr/alerts.cfm";
    public const string Alternative = "https://w2.meteo.gr/alerts.cfm";
    private static readonly string[] Candidates = [Primary, Alternative];

    public static HttpClient CreateClient() => new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });

    public static async Task<string?> ResolveAsync(HttpClient client, CancellationToken ct = default)
    {
        foreach (var url in Candidates)
        {
            ct.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead,
                    timeout.Token).ConfigureAwait(false);
                // Reject error pages, redirects and non-HTML responses. The alternate
                // is a known map endpoint, not a guessed URL or an unrelated homepage.
                if (response.IsSuccessStatusCode &&
                    string.Equals(response.Content.Headers.ContentType?.MediaType, "text/html",
                        StringComparison.OrdinalIgnoreCase))
                    return url;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
            {
                ct.ThrowIfCancellationRequested();
            }
        }
        return null;
    }
}
