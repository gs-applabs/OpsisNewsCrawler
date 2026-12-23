using System.Net;
using System.Net.Http;
using System.Text;
using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class WeatherWarningLinksTests
{
    private sealed class Handler(params HttpStatusCode[] statuses) : HttpMessageHandler
    {
        public List<string> Requested { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Requested.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(statuses[Requested.Count - 1])
            { Content = new StringContent("<html>map</html>", Encoding.UTF8, "text/html") });
        }
    }

    [Fact]
    public async Task PrimarySuccessDoesNotProbeAlternative()
    {
        var handler = new Handler(HttpStatusCode.OK);
        using var client = new HttpClient(handler);
        Assert.Equal(WeatherWarningLinks.Primary, await WeatherWarningLinks.ResolveAsync(client));
        Assert.Equal(new[]{WeatherWarningLinks.Primary}, handler.Requested);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Redirect)]
    public async Task PrimaryFailureUsesOnlyKnownAlternateMap(HttpStatusCode status)
    {
        var handler = new Handler(status, HttpStatusCode.OK);
        using var client = new HttpClient(handler);
        Assert.Equal(WeatherWarningLinks.Alternative, await WeatherWarningLinks.ResolveAsync(client));
        Assert.Equal(new[]{WeatherWarningLinks.Primary, WeatherWarningLinks.Alternative}, handler.Requested);
    }

    [Fact]
    public async Task BothUnavailableReturnNoDeadLink()
    {
        var handler = new Handler(HttpStatusCode.NotFound, HttpStatusCode.NotFound);
        using var client = new HttpClient(handler);
        Assert.Null(await WeatherWarningLinks.ResolveAsync(client));
        Assert.Equal(2, handler.Requested.Count);
    }

    [Fact]
    public async Task CancellationDoesNotProbeEitherMap()
    {
        var handler = new Handler(HttpStatusCode.OK);
        using var client = new HttpClient(handler);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WeatherWarningLinks.ResolveAsync(client, cts.Token));
        Assert.Empty(handler.Requested);
    }
}
