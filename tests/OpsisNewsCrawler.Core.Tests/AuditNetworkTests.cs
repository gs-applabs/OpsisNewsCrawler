using System.Net;
using System.Net.Sockets;
using System.Text;
using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

/// <summary>Full audit (2026-11-24): redirects and IPv6-embedded IPv4 addresses must not reach the local network.</summary>
public sealed class AuditNetworkTests
{
    private sealed class Script : HttpMessageHandler
    {
        private readonly Func<Uri, HttpResponseMessage> next;
        public List<Uri> Seen { get; } = new();
        public Script(Func<Uri, HttpResponseMessage> next) => this.next = next;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        { Seen.Add(request.RequestUri!); return Task.FromResult(next(request.RequestUri!)); }
    }

    private static HttpResponseMessage Redirect(string to, HttpStatusCode code = HttpStatusCode.Found)
    { var r = new HttpResponseMessage(code); r.Headers.Location = new Uri(to, UriKind.RelativeOrAbsolute); return r; }

    private static HttpClient Client(Script s) => new(new RedirectGuardHandler(s));

    [Theory]
    [InlineData("http://127.0.0.1/admin")]
    [InlineData("https://localhost/x")]
    [InlineData("https://192.168.1.1/")]
    [InlineData("https://printer/")]
    [InlineData("https://[::ffff:10.0.0.5]/")]
    [InlineData("https://[64:ff9b::a00:1]/")]
    [InlineData("https://[2002:c0a8:0101::1]/")]
    public async Task PublicFeedCannotRedirectToLocalOrPrivateAddress(string target)
    {
        var s = new Script(u => u.Host == "feeds.example.com" ? Redirect(target) : new HttpResponseMessage(HttpStatusCode.OK));
        await Assert.ThrowsAsync<HttpRequestException>(() => Client(s).GetAsync("https://feeds.example.com/rss"));
        Assert.Single(s.Seen);   // the local address was never contacted
    }

    [Fact]
    public async Task AssetClientNeverContactsExplicitLocalOrigin()
    {
        var s = new Script(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var client = new HttpClient(new RedirectGuardHandler(s, publicOnly: true));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("http://127.0.0.1/icon"));
        Assert.Empty(s.Seen);
    }

    [Fact]
    public void ResolvedAddressCandidatesExcludePrivateAndEmbeddedPrivateAddresses()
    {
        var addresses = new[] { "127.0.0.1", "10.0.0.2", "::ffff:192.168.1.1", "8.8.8.8", "2606:4700:4700::1111" }.Select(IPAddress.Parse);
        Assert.Equal(new[] { IPAddress.Parse("8.8.8.8"), IPAddress.Parse("2606:4700:4700::1111") }, NetGuard.PublicAddresses(addresses));
        Assert.Empty(NetGuard.PublicAddresses(new[] { IPAddress.Loopback, IPAddress.IPv6Loopback }));
    }

    private sealed class SystemStyleProxy(Func<Uri, Uri?> answer) : IWebProxy
    {
        public ICredentials? Credentials { get; set; }
        public Uri? GetProxy(Uri destination) => answer(destination);
        public bool IsBypassed(Uri host) => false;   // as the Windows system proxy does
    }

    [Theory]
    [InlineData("https://feeds.example.org/rss", false)]
    [InlineData("https://feeds.example.org/rss", true)]
    [InlineData("http://feeds.example.org/rss", false)]
    public void ASystemProxyWithNoProxyForTheAddressIsADirectRoute(string address, bool answersWithTheAddress)
    {
        var target = new Uri(address);
        var proxy = new SystemStyleProxy(u => answersWithTheAddress ? u : null);
        Assert.Equal(RedirectGuardHandler.ProxyRoute.DirectOrLocal, RedirectGuardHandler.ClassifyProxyRoute(target, proxy, out var endpoint));
        Assert.Null(endpoint);
        RedirectGuardHandler.ValidateProxyRoute(target, proxy);
    }

    [Fact]
    public void ASystemProxyThatNamesAProxyIsStillNotBypassed()
    {
        var target = new Uri("https://feeds.example.org/rss");
        var proxy = new SystemStyleProxy(_ => new Uri("http://127.0.0.1:8080"));
        Assert.Equal(RedirectGuardHandler.ProxyRoute.PinnedAnonymousHttp, RedirectGuardHandler.ClassifyProxyRoute(target, proxy, out _));
        Assert.Throws<HttpRequestException>(() => RedirectGuardHandler.ValidateProxyRoute(target, proxy));
    }

    [Fact]
    public void ProxyPolicyRejectsUnverifiablePublicRoutesWithoutBypassingConfiguredProxy()
    {
        var proxy = new WebProxy("http://127.0.0.1:8080");
        var publicUri = new Uri("https://feeds.example.org/rss");
        Assert.Throws<HttpRequestException>(() => RedirectGuardHandler.ValidateProxyRoute(publicUri, proxy));
        RedirectGuardHandler.ValidateProxyRoute(new Uri("http://192.168.1.1/rss"), proxy);
        proxy.BypassList = new[] { @"^https://feeds\.example\.org" };
        RedirectGuardHandler.ValidateProxyRoute(publicUri, proxy);
    }

    [Fact]
    public async Task ConfiguredLocalFeedUsesProxyButPublicHttpRouteIsRejectedBeforeConnection()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var proxy = new WebProxy($"http://127.0.0.1:{port}");
        using var client = new HttpClient(new RedirectGuardHandler(false, proxy));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.GetAsync("http://feeds.example.org/rss", deadline.Token));
        Assert.False(listener.Pending());
        var server = Task.Run(async () =>
        {
            using var connection = await listener.AcceptTcpClientAsync(deadline.Token);
            using var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            var first = await reader.ReadLineAsync(deadline.Token);
            while (await reader.ReadLineAsync(deadline.Token) is { Length: > 0 }) { }
            var response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nOK");
            await stream.WriteAsync(response, deadline.Token);
            return first;
        }, deadline.Token);
        Assert.Equal("OK", await client.GetStringAsync("http://192.168.1.1/rss", deadline.Token));
        Assert.StartsWith("GET http://192.168.1.1/rss ", await server);
    }

    [Fact]
    public async Task PublicHttpsProxyUsesNumericConnectAndDoesNotRetryAfterRefusal()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var proxy = new WebProxy($"http://127.0.0.1:{port}");
        using var client = new HttpClient(new RedirectGuardHandler(false, proxy));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var server = Task.Run(async () =>
        {
            using var connection = await listener.AcceptTcpClientAsync(deadline.Token);
            using var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            var first = await reader.ReadLineAsync(deadline.Token);
            var headers = new List<string>();
            while (await reader.ReadLineAsync(deadline.Token) is { Length: > 0 } line) headers.Add(line);
            await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\n\r\n"), deadline.Token);
            return (first, headers);
        }, deadline.Token);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://8.8.8.8/rss", deadline.Token));
        var seen = await server;
        Assert.Equal("CONNECT 8.8.8.8:443 HTTP/1.1", seen.first);
        Assert.Equal(new[] { "Host: 8.8.8.8:443" }, seen.headers);
        Assert.False(listener.Pending());
    }

    [Fact]
    public async Task AuthenticatedPublicProxyRemainsBlockedWithoutNetwork()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var proxy = new WebProxy($"http://127.0.0.1:{port}") { Credentials = new NetworkCredential("test", "test") };
        using var client = new HttpClient(new RedirectGuardHandler(false, proxy));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://8.8.8.8/rss"));
        Assert.False(listener.Pending());
    }

    [Fact]
    public void ProxyDiagnosticsClassifyWithoutDisclosingEndpointOrCredentials()
    {
        var target = new Uri("https://feeds.example.org/rss");
        var proxy = new WebProxy("http://127.0.0.1:8080");
        Assert.Equal(RedirectGuardHandler.ProxyRoute.PinnedAnonymousHttp, RedirectGuardHandler.ClassifyProxyRoute(target, proxy, out _));
        Assert.Equal(RedirectGuardHandler.ProxyRoute.PublicHttpBlocked, RedirectGuardHandler.ClassifyProxyRoute(new Uri("http://feeds.example.org/rss"), proxy, out _));
        proxy.Credentials = new NetworkCredential("test", "secret");
        Assert.Equal(RedirectGuardHandler.ProxyRoute.ConfiguredCredentialsBlocked, RedirectGuardHandler.ClassifyProxyRoute(target, proxy, out var blocked));
        Assert.Null(blocked);
        var unsupported = new WebProxy("https://127.0.0.1:8080");
        Assert.Equal(RedirectGuardHandler.ProxyRoute.UnsupportedEndpointBlocked, RedirectGuardHandler.ClassifyProxyRoute(target, unsupported, out blocked));
        Assert.Null(blocked);
        proxy.BypassList = new[] { @"^https://feeds\.example\.org" };
        Assert.Equal(RedirectGuardHandler.ProxyRoute.DirectOrLocal, RedirectGuardHandler.ClassifyProxyRoute(target, proxy, out _));
    }

    [Fact]
    public async Task SuccessfulConnectStillRejectsUntrustedTlsCertificate()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var key = System.Security.Cryptography.RSA.Create(2048);
        var request = new System.Security.Cryptography.X509Certificates.CertificateRequest(
            "CN=untrusted-test.invalid", key, System.Security.Cryptography.HashAlgorithmName.SHA256,
            System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(10));
        using var client = new HttpClient(new RedirectGuardHandler(false, new WebProxy($"http://127.0.0.1:{port}")));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var server = Task.Run(async () =>
        {
            using var connection = await listener.AcceptTcpClientAsync(deadline.Token);
            using var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            var first = await reader.ReadLineAsync(deadline.Token);
            while (await reader.ReadLineAsync(deadline.Token) is { Length: > 0 }) { }
            await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n"), deadline.Token);
            using var tls = new System.Net.Security.SslStream(stream, leaveInnerStreamOpen: true);
            try
            {
                await tls.AuthenticateAsServerAsync(new System.Net.Security.SslServerAuthenticationOptions
                {
                    ServerCertificate = certificate,
                    EnabledSslProtocols = System.Security.Authentication.SslProtocols.Tls12
                }, deadline.Token);
                // Even if the server side completes its handshake, no HTTP data may follow.
                var bytes = new byte[1];
                Assert.Equal(0, await tls.ReadAsync(bytes.AsMemory(), deadline.Token));
            }
            catch (Exception ex) when (ex is System.Security.Authentication.AuthenticationException or IOException) { }
            return first;
        }, deadline.Token);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://8.8.8.8/rss", deadline.Token));
        Assert.Equal("CONNECT 8.8.8.8:443 HTTP/1.1", await server);
        Assert.False(listener.Pending());
    }

    [Fact]
    public async Task CredentialBearingOriginIsRejectedBeforeTransport()
    {
        var handler = new Script(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var client = Client(handler);
        const string address = "https://user:pass@feeds.example.org/rss";
        Assert.False(NetGuard.IsPublicHttpUrl(address));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(address));
        Assert.Empty(handler.Seen);
    }

    [Fact]
    public async Task HttpsToHttpDowngradeIsRefusedButRelativeRedirectWorks()
    {
        var s = new Script(u => u.AbsolutePath == "/old" ? Redirect("/new", HttpStatusCode.MovedPermanently)
            : u.AbsolutePath == "/new" ? new HttpResponseMessage(HttpStatusCode.OK)
            : Redirect("http://feeds.example.com/plain"));
        using var ok = await Client(s).GetAsync("https://feeds.example.com/old");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        await Assert.ThrowsAsync<HttpRequestException>(() => Client(s).GetAsync("https://feeds.example.com/other"));
    }

    [Fact]
    public async Task RedirectLoopStopsAfterFiveHops()
    {
        var s = new Script(u => Redirect("https://feeds.example.com/" + Guid.NewGuid().ToString("N")));
        await Assert.ThrowsAsync<HttpRequestException>(() => Client(s).GetAsync("https://feeds.example.com/start"));
        Assert.Equal(RedirectGuardHandler.MaxRedirects + 1, s.Seen.Count);
    }

    [Fact]
    public async Task FeedConfiguredOnTheLocalNetworkMayRedirectInsideIt()
    {
        var s = new Script(u => u.AbsolutePath == "/a" ? Redirect("http://192.168.1.20/b") : new HttpResponseMessage(HttpStatusCode.OK));
        using var ok = await Client(s).GetAsync("http://192.168.1.10/a");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }


    [Theory]
    [InlineData("https://127.0.0.1/private")]
    [InlineData("https://192.168.1.20/private")]
    [InlineData("https://[::ffff:10.0.0.5]/private")]
    public async Task LocalFeedRedirectedToPublicHostCannotReturnToPrivateNetwork(string privateTarget)
    {
        var script = new Script(uri => uri.AbsolutePath switch
        {
            "/start" => Redirect("https://feeds.example.org/hop"),
            "/hop" => Redirect(privateTarget),
            _ => new HttpResponseMessage(HttpStatusCode.OK)
        });
        using var client = Client(script);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://192.168.1.10/start"));
        Assert.Equal(2, script.Seen.Count);
        Assert.Equal("feeds.example.org", script.Seen[1].Host);
    }

    [Fact]
    public async Task LocalFeedMayEnterAndRemainOnPublicNetwork()
    {
        var script = new Script(uri => uri.AbsolutePath switch
        {
            "/start" => Redirect("https://feeds.example.org/hop"),
            "/hop" => Redirect("https://cdn.example.org/final"),
            _ => new HttpResponseMessage(HttpStatusCode.OK)
        });
        using var client = Client(script);
        using var response = await client.GetAsync("https://192.168.1.10/start");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, script.Seen.Count);
        Assert.Equal("cdn.example.org", script.Seen[2].Host);
    }

    [Theory]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("64:ff9b::7f00:1", false)]
    [InlineData("2002:7f00:1::", false)]
    [InlineData("::10.1.2.3", false)]
    [InlineData("198.18.0.1", false)]
    [InlineData("2606:4700:4700::1111", true)]
    [InlineData("8.8.8.8", true)]
    public void IpAddressesAreClassifiedIncludingEmbeddedIPv4(string ip, bool isPublic) =>
        Assert.Equal(isPublic, NetGuard.IsPublicHost(ip.Contains(':') ? "[" + ip + "]" : ip));
}

public sealed class AuditPriceAlertTests
{
    [Fact]
    public void ZeroOrNegativePriceNeverFiresOrRearmsAPriceRule()
    {
        var instrument = new QuoteInstrument(QuoteSource.Yahoo, "ABC", "ABC", "A", "A", "€", enabled: true);
        var rule = new PriceAlert { Source = instrument.Source, Code = instrument.Code, Metric = "price", Threshold = 10, Above = false };
        var bad = new MarketQuote("ABC", "A", 0m, null, DateTimeOffset.UtcNow);
        Assert.Empty(PriceAlertCheck.Evaluate(new[] { rule }, new[] { (instrument, bad) }));
        Assert.Empty(PriceAlertCheck.Evaluate(new[] { rule }, new[] { (instrument, bad with { Price = -3m }) }));
        Assert.Single(PriceAlertCheck.Evaluate(new[] { rule }, new[] { (instrument, bad with { Price = 9m }) }));
        Assert.True(rule.Fired);
        Assert.Empty(PriceAlertCheck.Evaluate(new[] { rule }, new[] { (instrument, bad) }));
        Assert.True(rule.Fired);   // a bad value did not re-arm it
    }
}

public sealed class AuditM3uTests
{
    [Fact]
    public void PlaylistCannotBeInjectedThroughUrlOrTitle()
    {
        var evil = new MediaSuiteAsset("https://example.com/a.mp4\n#EXTINF:-1,Fake\nhttps://evil.example/x", "ok", null, "video/mp4");
        Assert.False(MediaSuiteBridge.IsSafeRemoteAsset(evil));
        var spaced = new MediaSuiteAsset("https://example.com/a b.mp4", "ok", null, null);
        Assert.False(MediaSuiteBridge.IsSafeRemoteAsset(spaced));
        var good = new MediaSuiteAsset("https://example.com/a.mp4", "T\r\n#EXTINF:-1,Fake\u0007" + new string('x', 400), "Agency", "video/mp4");
        var lines = MediaSuiteBridge.ExportM3u(new[] { evil, good }).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);   // #EXTM3U, one #EXTINF, one URL
        Assert.StartsWith("#EXTINF:-1,Agency", lines[1]);
        Assert.True(lines[1].Length <= 12 + 400 + 300);
        Assert.Equal("https://example.com/a.mp4", lines[2]);
    }
}

public sealed class AuditTopicTests
{
    [Fact]
    public void NullTermsFromAHandEditedConfigAreIgnoredAndCaseDoesNotMatter()
    {
        var item = new NewsItem("Earthquake in ATHENS", "https://example.org/a", "Source", new DateTimeOffset(2026, 11, 24, 8, 0, 0, TimeSpan.Zero));
        var topic = new TopicWatch { Name = "Quakes", Terms = new List<string> { null!, "  ", "earthquake" }, Region = "Athens" };
        var hit = Assert.Single(TopicMatcher.Find(new[] { item }, new[] { topic }));
        Assert.Equal(35, hit.Score);
        Assert.Empty(TopicMatcher.Find(new[] { item }, new[] { new TopicWatch { Name = "x", Terms = null! } }));
    }
}
