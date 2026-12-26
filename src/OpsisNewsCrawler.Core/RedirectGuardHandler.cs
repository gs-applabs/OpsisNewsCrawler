using System.Net;
using System.Net.Sockets;
using System.Text;

namespace OpsisNewsCrawler.Core;

/// <summary>
/// Follows redirects itself so that a public feed can never bounce the program onto the user's own machine or local network
/// (loopback, private ranges, single-label names) or from HTTPS down to plain HTTP. A feed that the user configured on a
/// local address may still redirect inside the local network, until its chain reaches a public host.
/// At most five hops; only GET/HEAD are followed.
/// </summary>
public sealed class RedirectGuardHandler : DelegatingHandler
{
    public const int MaxRedirects = 5;

    private readonly bool publicOnly;
    private readonly IWebProxy? transportProxy;
    private readonly Lazy<HttpMessageInvoker>? pinnedProxyTransport;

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
        // A separate transport pool is created only on actual demand. Its callback can
        // only open a verified-IP CONNECT tunnel through the configured proxy, never a direct socket.
        pinnedProxyTransport = new Lazy<HttpMessageInvoker>(() => new HttpMessageInvoker(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            ConnectCallback = (context, ct) => ConnectThroughProxyAsync(context, proxy, ct)
        }));
    }

    // The Windows system proxy (automatic detection, no proxy for this address) never reports "bypassed": it answers
    // with no proxy, or with the address itself, and the transport then connects directly through the checked callback.
    private static bool UsesNoProxy(Uri destination, IWebProxy proxy) =>
        proxy.IsBypassed(destination) || proxy.GetProxy(destination) is not { } via || via == destination;

    internal static void ValidateProxyRoute(Uri destination, IWebProxy proxy)
    {
        if (NetGuard.IsPublicHost(destination.IdnHost) && !UsesNoProxy(destination, proxy))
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

    // Only anonymous HTTP CONNECT proxies are supported by this restricted route.
    // Authenticated, SOCKS and HTTPS proxies require a separately verified implementation.
    internal enum ProxyRoute
    {
        DirectOrLocal, PinnedAnonymousHttp, PublicHttpBlocked, ConfiguredCredentialsBlocked, UnsupportedEndpointBlocked
    }

    // Report only a classification: never disclose a proxy address, user name or secret.
    internal static ProxyRoute ClassifyProxyRoute(Uri target, IWebProxy proxy, out Uri? endpoint)
    {
        endpoint = null;
        if (!NetGuard.IsPublicHost(target.IdnHost) || UsesNoProxy(target, proxy)) return ProxyRoute.DirectOrLocal;
        if (target.Scheme != Uri.UriSchemeHttps) return ProxyRoute.PublicHttpBlocked;
        if (proxy.Credentials is not null) return ProxyRoute.ConfiguredCredentialsBlocked;
        var candidate = proxy.GetProxy(target);
        if (candidate is not { IsAbsoluteUri: true } || candidate.Scheme != Uri.UriSchemeHttp ||
            !string.IsNullOrEmpty(candidate.UserInfo) ||
            candidate.AbsolutePath != "/" || !string.IsNullOrEmpty(candidate.Query) ||
            !string.IsNullOrEmpty(candidate.Fragment)) return ProxyRoute.UnsupportedEndpointBlocked;
        endpoint = candidate;
        return ProxyRoute.PinnedAnonymousHttp;
    }

    private static async ValueTask<Stream> ConnectThroughProxyAsync(
        SocketsHttpConnectionContext context, IWebProxy proxy, CancellationToken ct)
    {
        var target = context.InitialRequestMessage.RequestUri ?? throw new HttpRequestException("missing tunnel target");
        if (ClassifyProxyRoute(target, proxy, out var endpoint) != ProxyRoute.PinnedAnonymousHttp || endpoint is null)
            throw new HttpRequestException("verified proxy route unavailable");
        if (!string.Equals(context.DnsEndPoint.Host.Trim('[', ']', '.'), target.IdnHost.Trim('[', ']', '.'), StringComparison.OrdinalIgnoreCase) ||
            context.DnsEndPoint.Port != target.Port)
            throw new HttpRequestException("unexpected tunnel destination");
        var addresses = NetGuard.PublicAddresses(await Dns.GetHostAddressesAsync(target.IdnHost, ct).ConfigureAwait(false));
        // One checked numeric target, no retries or fallback to a proxy-resolved hostname.
        var address = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addresses.FirstOrDefault();
        if (address is null) throw new HttpRequestException("no permitted resolved address for proxy tunnel");
        var authority = address.AddressFamily == AddressFamily.InterNetworkV6
            ? $"[{address}]:{target.Port}" : $"{address}:{target.Port}";
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        NetworkStream? stream = null;
        try
        {
            await socket.ConnectAsync(endpoint.IdnHost, endpoint.Port, ct).ConfigureAwait(false);
            stream = new NetworkStream(socket, ownsSocket: true);
            var request = Encoding.ASCII.GetBytes($"CONNECT {authority} HTTP/1.1\r\nHost: {authority}\r\n\r\n");
            await stream.WriteAsync(request, ct).ConfigureAwait(false);
            // Do not buffer past the CONNECT headers, since the returned stream belongs to TLS.
            var header = new byte[8192];
            var count = 0;
            while (count < header.Length)
            {
                if (await stream.ReadAsync(header.AsMemory(count, 1), ct).ConfigureAwait(false) == 0)
                    throw new HttpRequestException("proxy closed before CONNECT response");
                count++;
                if (count >= 4 && header[count - 4] == 13 && header[count - 3] == 10 &&
                    header[count - 2] == 13 && header[count - 1] == 10) break;
            }
            if (count < 4 || header[count - 4] != 13 || header[count - 3] != 10 ||
                header[count - 2] != 13 || header[count - 1] != 10)
                throw new HttpRequestException("proxy CONNECT response exceeds header limit");
            var first = Encoding.ASCII.GetString(header, 0, count).Split("\r\n", 2)[0].Split(' ', 3);
            if (first.Length < 2 || first[0] is not ("HTTP/1.0" or "HTTP/1.1") || first[1] != "200")
                throw new HttpRequestException("proxy refused verified-IP CONNECT");
            // SocketsHttpHandler performs TLS to the original hostname with its standard certificate validation.
            return stream;
        }
        catch
        {
            if (stream is not null) stream.Dispose(); else socket.Dispose();
            throw;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && pinnedProxyTransport is { IsValueCreated: true }) pinnedProxyTransport.Value.Dispose();
        base.Dispose(disposing);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var origin = request.RequestUri ?? throw new InvalidOperationException("request without an address");
        if (!origin.IsAbsoluteUri || origin.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(origin.UserInfo))
            throw new HttpRequestException("unsupported or credential-bearing origin refused");
        var originIsPublic = NetGuard.IsPublicHost(origin.IdnHost);
        var publicChain = publicOnly || originIsPublic;
        if (publicOnly && !originIsPublic) throw new HttpRequestException("local or private origin refused");
        var hops = 0;
        var original = request;
        try
        {
        while (true)
        {
            var destination = request.RequestUri!;
            // Never hand an arbitrary public hostname to a remote-DNS proxy. A supported
            // HTTPS request can instead tunnel to a locally checked numeric public IP.
            HttpResponseMessage response;
            var route = transportProxy is null ? ProxyRoute.DirectOrLocal : ClassifyProxyRoute(destination, transportProxy, out _);
            if (route == ProxyRoute.PinnedAnonymousHttp)
                response = await pinnedProxyTransport!.Value.SendAsync(request, cancellationToken).ConfigureAwait(false);
            else if (route == ProxyRoute.DirectOrLocal)
            {
                if (transportProxy is not null) ValidateProxyRoute(destination, transportProxy);
                response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            else throw new HttpRequestException($"public destination cannot be verified through the configured proxy ({route})");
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
            // A locally configured feed may enter a public network, but that
            // public endpoint cannot inherit the original permission to contact LAN hosts.
            var nextIsPublic = NetGuard.IsPublicHost(next.IdnHost);
            if (publicChain && !nextIsPublic)
                throw new HttpRequestException("redirect to a local or private address refused");
            publicChain |= nextIsPublic;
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
