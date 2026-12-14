using System.Net;
using System.Text;
using System.Text.Json;
using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class KombosGatewayTests
{
    private static readonly string Token = new('A', 64);

    private sealed class Handler(Func<HttpRequestMessage, string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<(Uri Uri, string? Authorization, string Body)> Requests = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Requests.Add((request.RequestUri!, request.Headers.Authorization?.ToString(), body));
            return answer(request, body);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact] public void GatewayNeedsPermissionAndNeverFallsBackToThePaidKey()
    {
        Assert.False(new AppConfig().AiGatewayEnabled);
        Assert.Equal(AiRouteKind.None, KombosGateway.Route(false, 8420, Token, ""));
        Assert.Equal(AiRouteKind.DirectKey, KombosGateway.Route(false, 8420, Token, "own-key"));
        Assert.Equal(AiRouteKind.KombosGateway, KombosGateway.Route(true, 8420, Token, "own-key"));
        Assert.Equal(AiRouteKind.None, KombosGateway.Route(true, 8420, "", "own-key"));
        Assert.Equal(AiRouteKind.None, KombosGateway.Route(true, 0, Token, "own-key"));
    }

    [Fact] public async Task AsksOnlyTheLoopbackAddressWithTheLocalTokenAndTheContractShape()
    {
        var handler = new Handler((_, _) => Json("{\"model\":\"x\",\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\" ok \"}}]}"));
        var answer = await KombosGateway.AskAsync(8420, Token, "rules",
            new[] { new AiMessage("assistant", "orphan"), new AiMessage("user", "q") }, default, handler);
        Assert.Equal("ok", answer);
        var (uri, authorization, body) = Assert.Single(handler.Requests);
        Assert.Equal("http://127.0.0.1:8420/v1/chat/completions", uri.ToString());
        Assert.Equal("Bearer " + Token, authorization);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal("kombos-auto", doc.RootElement.GetProperty("model").GetString());
        Assert.False(doc.RootElement.GetProperty("stream").GetBoolean());
        Assert.Equal(new[] { "system", "user" }, doc.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("role").GetString()));
    }

    [Theory]
    [InlineData(401, "Kombos: local token refused")]
    [InlineData(502, "Kombos: all providers failed")]
    [InlineData(503, "Kombos: busy or no provider configured")]
    public async Task RefusalsBecomeShortMessagesWithoutTheToken(int status, string message)
    {
        var handler = new Handler((_, _) => Json("{\"error\":\"" + Token + "\"}", (HttpStatusCode)status));
        var error = await Assert.ThrowsAsync<AiException>(() => KombosGateway.AskAsync(8420, Token, "", new[] { new AiMessage("user", "q") }, default, handler));
        Assert.Equal(message, error.Message);
        Assert.Single(handler.Requests);   // no retry: a second request could be billed
    }

    [Fact] public async Task AbsentGatewayAndUnusableSettingsFailLocally()
    {
        var handler = new Handler((_, _) => throw new HttpRequestException("refused"));
        Assert.False(await KombosGateway.IsAvailableAsync(8420, Token, default, handler));
        Assert.Equal("Kombos: not running", (await Assert.ThrowsAsync<AiException>(() =>
            KombosGateway.AskAsync(8420, Token, "", new[] { new AiMessage("user", "q") }, default, handler))).Message);
        handler.Requests.Clear();
        Assert.False(await KombosGateway.IsAvailableAsync(8420, "short", default, handler));
        await Assert.ThrowsAsync<AiException>(() => KombosGateway.AskAsync(70000, Token, "", Array.Empty<AiMessage>(), default, handler));
        Assert.Empty(handler.Requests);
    }

    [Fact] public async Task DiscoveryNeedsTheAutomaticModelAndCallerCancellationIsNotAFault()
    {
        Assert.True(await KombosGateway.IsAvailableAsync(8420, Token, default, new Handler((_, _) => Json("{\"data\":[{\"id\":\"kombos-auto\"}]}"))));
        Assert.False(await KombosGateway.IsAvailableAsync(8420, Token, default, new Handler((_, _) => Json("{\"data\":[]}"))));
        Assert.False(await KombosGateway.IsAvailableAsync(8420, Token, default, new Handler((_, _) => Json("<html>"))));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => KombosGateway.AskAsync(8420, Token, "", new[] { new AiMessage("user", "q") },
            cancelled.Token, new Handler((_, _) => Json("{}"))));
    }
}
