using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>Where a question of the assistant goes.</summary>
public enum AiRouteKind { None, DirectKey, KombosGateway }

/// <summary>
/// Optional local AI gateway of Kombos (contract: Kombos docs/GATEWAY-CLIENT-CONTRACT.md). Loopback only, with the local bearer
/// token the user generated in Kombos; provider keys stay in Kombos. Off until the user turns it on.
/// </summary>
public static class KombosGateway
{
    public const int DefaultPort = 8420;
    public const string Model = "kombos-auto";
    private const int MaxAnswerBytes = 4 * 1024 * 1024;

    /// <summary>The token Kombos generates: 64 hexadecimal characters.</summary>
    public static bool IsValidToken(string? token) => token is { Length: 64 } && token.All(Uri.IsHexDigit);
    public static bool IsValidPort(int port) => port is > 0 and <= 65535;

    /// <summary>
    /// The gateway wins when it is switched on and usable. When it is switched on but its token or port is unusable there is
    /// no route: a question is never sent to the paid API of the own key instead of the gateway the user chose.
    /// </summary>
    public static AiRouteKind Route(bool gatewayEnabled, int port, string? gatewayToken, string? ownKey) =>
        gatewayEnabled
            ? IsValidPort(port) && IsValidToken(gatewayToken) ? AiRouteKind.KombosGateway : AiRouteKind.None
            : string.IsNullOrEmpty(ownKey) ? AiRouteKind.None : AiRouteKind.DirectKey;

    /// <summary>True when the gateway answers and offers its automatic model. Never calls an AI provider and never throws for a network fault.</summary>
    public static async Task<bool> IsAvailableAsync(int port, string token, CancellationToken ct, HttpMessageHandler? handler = null)
    {
        if (!IsValidPort(port) || !IsValidToken(token)) return false;
        using var client = CreateClient(handler, TimeSpan.FromSeconds(3));
        using var request = Request(HttpMethod.Get, port, "models", token);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return false;
            var bytes = await DownloadPolicy.ReadLimitedBytesAsync(response.Content, 64 * 1024, ct).ConfigureAwait(false);
            if (bytes is null) return false;
            using var doc = JsonDocument.Parse(bytes);
            return doc.RootElement.GetProperty("data").EnumerateArray()
                .Any(m => m.TryGetProperty("id", out var id) && id.GetString() == Model);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException
            or KeyNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>One non-streaming completion. Throws <see cref="AiException"/> with a message that can be shown (never the token).</summary>
    public static async Task<string> AskAsync(int port, string token, string system, IReadOnlyList<AiMessage> conversation,
        CancellationToken ct, HttpMessageHandler? handler = null)
    {
        if (!IsValidPort(port) || !IsValidToken(token)) throw new AiException("Kombos: not configured");
        var messages = new List<object>();
        if (!string.IsNullOrWhiteSpace(system)) messages.Add(new { role = "system", content = system });
        // The gateway accepts user and assistant turns only, and the history must not start with an answer.
        messages.AddRange(conversation.Where(m => m.Role is "user" or "assistant")
            .SkipWhile(m => m.Role == "assistant").Select(m => (object)new { role = m.Role, content = m.Text }));
        using var client = CreateClient(handler, TimeSpan.FromSeconds(100));   // longer than the gateway's own 90 s limit
        using var request = Request(HttpMethod.Post, port, "chat/completions", token);
        request.Content = new StringContent(JsonSerializer.Serialize(new { model = Model, messages, stream = false }),
            Encoding.UTF8, "application/json");
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new AiException(ErrorText(response.StatusCode));
            var bytes = await DownloadPolicy.ReadLimitedBytesAsync(response.Content, MaxAnswerBytes, ct).ConfigureAwait(false)
                ?? throw new AiException("Kombos: answer too large");
            return ParseAnswer(bytes);
        }
        catch (HttpRequestException) { throw new AiException("Kombos: not running"); }
        catch (IOException) { throw new AiException("Kombos: connection lost"); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new AiException("Kombos: timeout"); }
    }

    private static string ParseAnswer(byte[] json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var answer = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim();
            return string.IsNullOrEmpty(answer) ? throw new AiException("Kombos: empty answer") : answer;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new AiException("Kombos: unexpected answer");
        }
    }

    private static string ErrorText(HttpStatusCode status) => (int)status switch
    {
        401 => "Kombos: local token refused",
        502 => "Kombos: all providers failed",
        503 => "Kombos: busy or no provider configured",
        504 => "Kombos: timeout",
        var code => "Kombos: " + code
    };

    private static HttpRequestMessage Request(HttpMethod method, int port, string path, string token)
    {
        var request = new HttpRequestMessage(method, $"http://127.0.0.1:{port}/v1/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    // No proxy and no redirect: the token must never leave the loopback address.
    private static HttpClient CreateClient(HttpMessageHandler? handler, TimeSpan timeout) =>
        new(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false }, disposeHandler: handler is null)
        { Timeout = timeout };
}
