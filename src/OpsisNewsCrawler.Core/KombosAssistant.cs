using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>Explicit opt-in client of the Kombos loopback gateway, never a cloud fallback.</summary>
public static class KombosAssistant
{
    public const string Auto = "kombos-auto";
    public const string Local = "kombos-local";
    public static bool IsRoute(string? model) => model is Auto or Local;
    public static bool ValidToken(string? token) => token is { Length: 64 } && token.All(char.IsAsciiHexDigit);
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false
    }) { Timeout = TimeSpan.FromSeconds(110), MaxResponseContentBufferSize = 2 * 1024 * 1024 };

    /// <summary>Explicit metadata-only probe. No prompts, portfolio data or provider completion requests.</summary>
    public static async Task<bool> IsAvailableAsync(string token, string model, int port, CancellationToken ct)
    {
        if (!IsRoute(model) || !ValidToken(token) || port is < 1024 or > 65535) return false;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/v1/models");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return false;
            var bytes = await DownloadPolicy.ReadLimitedBytesAsync(response.Content, 64 * 1024, limit.Token).ConfigureAwait(false);
            if (bytes is null) return false;
            using var doc = JsonDocument.Parse(bytes);
            return doc.RootElement.GetProperty("data").EnumerateArray().Any(item =>
                item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var id) &&
                id.ValueKind == JsonValueKind.String && id.GetString() == model);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or
            JsonException or KeyNotFoundException or InvalidOperationException) { return false; }
    }

    public static async Task<string> AskAsync(string token, string model, string system,
        IReadOnlyList<AiMessage> history, CancellationToken ct, int port = 8420)
    {
        if (!IsRoute(model) || !ValidToken(token) || port is < 1024 or > 65535)
            throw new AiException("Invalid gateway route, token or port.");
        if (system == null || history == null || history.Count is < 1 or > 20 ||
            history.Any(m => m == null || m.Role is not ("user" or "assistant") || m.Text == null) ||
            !history.Any(m => m.Role == "user"))
            throw new AiException("Invalid conversation.");
        var messages = new List<object> { new { role = "system", content = system } };
        messages.AddRange(history.Select(m => (object)new { role = m.Role, content = m.Text }));
        var body = JsonSerializer.Serialize(new { model, messages, stream = false });
        if (Encoding.UTF8.GetByteCount(body) > 900000)
            throw new AiException("Conversation exceeds gateway request budget.");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/v1/chat/completions")
        { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new AiException($"Kombos gateway: HTTP {(int)response.StatusCode}");
            var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            // Do not accept a mismatched response for a local-only request.
            // This is contract validation, not proof of the server's behavior.
            if (model == Local && (!root.TryGetProperty("model", out var returnedModel) ||
                returnedModel.ValueKind != JsonValueKind.String || returnedModel.GetString() != Local))
                throw new AiException("Unexpected local gateway route.");
            var choices = root.GetProperty("choices");
            if (choices.GetArrayLength() != 1) throw new AiException("Unexpected gateway response.");
            var message = choices[0].GetProperty("message");
            if (message.GetProperty("role").GetString() != "assistant")
                throw new AiException("Unexpected gateway response role.");
            var text = message.GetProperty("content").GetString();
            if (string.IsNullOrWhiteSpace(text)) throw new AiException("Empty gateway response.");
            return text;
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new AiException("Gateway timeout."); }
        catch (HttpRequestException) { throw new AiException("Gateway unavailable."); }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        { throw new AiException("Unexpected gateway response."); }
    }
}
