using System.Net;
using System.Net.Sockets;

namespace OpsisNewsCrawler.Core;

/// <summary>
/// Follows redirects itself so that a public feed can never bounce the program onto the user's own machine or local network
/// (loopback, private ranges, single-label names) or from HTTPS down to plain HTTP. A feed that the user configured on a
/// local address may still redirect inside the local network. At most five hops; only GET/HEAD are followed.
/// </summary>
public sealed class RedirectGuardHandler : DelegatingHandler
{
    public const int MaxRedirects = 5;

    private readonly bool publicOnly;
    private readonly IWebProxy? transportProxy;

    public RedirectGuardHandler() : this(publicOnly: false) { }

    /// <summary>Downloaded article assets never have permission to contact local hosts.
    /// Explicit user-configured local feeds retain their existing policy.</summary>
    public RedirectGuardHandler(bool publicOnly) : this(publicOnly, HttpClient.DefaultProxy) { }

    internal RedirectGuardHandler(bool publicOnly, IWebProxy proxy) : this(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        Proxy = proxy,
        ConnectCallback = ConnectCheckedAsync
    }, publicOnly)
    {
        // Use the same proxy instance for policy and actual transport, rather than a later global default.
        transportProxy = proxy;
    }

    internal static void ValidateProxyRoute(Uri destination, IWebProxy proxy)
    {
        if (NetGuard.IsPublicHost(destination.IdnHost) && !proxy.IsBypassed(destination))
            throw new HttpRequestException("public destination cannot be verified through the configured proxy");
    }

    /// <summary>For tests: the handler underneath must NOT follow redirects itself.</summary>
    public RedirectGuardHandler(HttpMessageHandler inner, bool publicOnly = false) : base(inner)
    {
        this.publicOnly = publicOnly;
    }

    private static async ValueTask<Stream> ConnectCheckedAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var endpoint = context.DnsEndPoint;
        var uri = context.InitialRequestMessage.RequestUri ?? throw new HttpRequestException("missing connection URI");
        var requirePublic = NetGuard.IsPublicHost(uri.IdnHost);
        if (requirePublic &&
            (!string.Equals(endpoint.Host.Trim('[', ']', '.'), uri.IdnHost.Trim('[', ']', '.'), StringComparison.OrdinalIgnoreCase) || endpoint.Port != uri.Port))
            throw new HttpRequestException("unverified proxy destination refused");
        var addresses = await Dns.GetHostAddressesAsync(endpoint.Host, ct).ConfigureAwait(false);
        if (requirePublic) addresses = NetGuard.PublicAddresses(addresses);
        if (addresses.Length == 0) throw new HttpRequestException("no permitted resolved address");
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            // Connect to the checked IP list, leaving TLS/SNI and certificate validation
            // to SocketsHttpHandler. Do not reconnect by hostname after the DNS check.
            await socket.ConnectAsync(addresses, endpoint.Port, ct).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var origin = request.RequestUri ?? throw new InvalidOperationException("request without an address");
        if (!origin.IsAbsoluteUri || origin.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(origin.UserInfo))
            throw new HttpRequestException("unsupported or credential-bearing origin refused");
        var originIsPublic = NetGuard.IsPublicHost(origin.IdnHost);
        if (publicOnly && !originIsPublic) throw new HttpRequestException("local or private origin refused");
        var hops = 0;
        var original = request;
        try
        {
        while (true)
        {
            var destination = request.RequestUri!;
            // An HTTP proxy can resolve the hostname itself; the connection callback cannot
            // certify that target. Fail closed instead of silently bypassing proxy settings.
            if (transportProxy is not null) ValidateProxyRoute(destination, transportProxy);
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            response.RequestMessage ??= request;
            if (response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                    or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                || response.Headers.Location is null)
                return response;

            var current = request.RequestUri!;
            var next = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(current, response.Headers.Location);
            response.Dispose();

            if (++hops > MaxRedirects) throw new HttpRequestException("too many redirects");
            if ((next.Scheme != Uri.UriSchemeHttp && next.Scheme != Uri.UriSchemeHttps) || !string.IsNullOrEmpty(next.UserInfo))
                throw new HttpRequestException("redirect to an unsupported or credential-bearing address");
            if (current.Scheme == Uri.UriSchemeHttps && next.Scheme == Uri.UriSchemeHttp)
                throw new HttpRequestException("redirect from https to http refused");
            if ((originIsPublic || publicOnly) && !NetGuard.IsPublicHost(next.IdnHost))
                throw new HttpRequestException("redirect to a local or private address refused");
            if (request.Method != HttpMethod.Get && request.Method != HttpMethod.Head)
                throw new HttpRequestException("redirect of a non-GET request refused");

            var follow = new HttpRequestMessage(request.Method, next);
            foreach (var h in request.Headers)
            {
                // Conditional headers belong to the first address only.
                if (h.Key.Equals("If-None-Match", StringComparison.OrdinalIgnoreCase) || h.Key.Equals("If-Modified-Since", StringComparison.OrdinalIgnoreCase) || h.Key.Equals("Host", StringComparison.OrdinalIgnoreCase)) continue;
                if ((h.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase) || h.Key.Equals("Cookie", StringComparison.OrdinalIgnoreCase) || h.Key.Equals("Proxy-Authorization", StringComparison.OrdinalIgnoreCase)) &&
                    !string.Equals(current.GetLeftPart(UriPartial.Authority), next.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)) continue;
                follow.Headers.TryAddWithoutValidation(h.Key, h.Value);
            }
            if (!ReferenceEquals(request, original)) request.Dispose();
            request = follow;
        }
        }
        finally { if (!ReferenceEquals(request, original)) request.Dispose(); }
    }
}
