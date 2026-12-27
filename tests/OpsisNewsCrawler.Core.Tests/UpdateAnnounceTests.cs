using System.Net;
using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

[Collection("UpdateChecker cache")]
public sealed class UpdateAnnounceTests
{
    [Theory]
    [InlineData("", "v0.15.0", true)]
    [InlineData("v0.14.7", "v0.15.0", true)]
    [InlineData("v0.15.0", "v0.15.0", false)]      // already told: never again for the same version
    [InlineData("v0.15.0", "v0.15.1", true)]
    [InlineData("v0.15.0", "", false)]
    [InlineData(null, null, false)]
    [InlineData("v0.15.1", "v0.15.0", false)]
    [InlineData("v0.15.0", "0.15", false)]
    [InlineData("v0.15.0", "V0.15.0.0", false)]
    [InlineData("broken", "v0.15.0", true)]
    [InlineData("", "not-a-version", false)]
    public void AnnouncesOncePerVersion(string? last, string? found, bool expected) =>
        Assert.Equal(expected, UpdateAnnouncePolicy.ShouldAnnounce(last, found));

    [Theory]
    [InlineData("9.0", "9.0.0.0")]
    [InlineData("9.0.1", "9.0.1.0")]
    public void NotificationIdentityIgnoresMissingVersionComponents(string first, string second)
    {
        Assert.Equal(UpdateAnnouncePolicy.NotificationEventId(Version.Parse(first)),
            UpdateAnnouncePolicy.NotificationEventId(Version.Parse(second)));
        Assert.NotEqual(UpdateAnnouncePolicy.NotificationEventId(Version.Parse(first)),
            UpdateAnnouncePolicy.NotificationEventId(new Version(9, 1)));
    }

    [Fact]
    public void RefusedNotificationDoesNotConsumeTheVersion()
    {
        string? last = null;
        int presentations = 0;
        bool Present() { presentations++; return false; }
        Assert.False(UpdateAnnouncePolicy.TryAnnounce(last, "v9.0.0", Present, tag => last = tag));
        Assert.Null(last);
        Assert.Equal(1, presentations);
        Assert.True(UpdateAnnouncePolicy.TryAnnounce(last, "v9.0.0", () => true, tag => last = tag));
        Assert.Equal("v9.0.0", last);
        Assert.False(UpdateAnnouncePolicy.TryAnnounce(last, "9.0", () => throw new Exception("Duplicate presented"), tag => last = tag));
    }

    [Fact]
    public void FailedNotificationDoesNotMarkVersionSeen()
    {
        string? last = null;
        Assert.Throws<InvalidOperationException>(() => UpdateAnnouncePolicy.TryAnnounce(last, "v9.0.0",
            () => throw new InvalidOperationException("presenter failed"), tag => last = tag));
        Assert.Null(last);
    }

    [Fact]
    public void NotificationPreferencePreservesExistingWindowsDefaultAndRoundTrips()
    {
        var config = System.Text.Json.JsonSerializer.Deserialize<AppConfig>("{}")!;
        Assert.False(config.UseCustomUpdateNotification);
        config.UseCustomUpdateNotification = true;
        var restored = System.Text.Json.JsonSerializer.Deserialize<AppConfig>(
            System.Text.Json.JsonSerializer.Serialize(config))!;
        Assert.True(restored.UseCustomUpdateNotification);
    }

    private sealed class Handler : HttpMessageHandler
    {
        public readonly List<string?> IfNoneMatch = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            IfNoneMatch.Add(request.Headers.TryGetValues("If-None-Match", out var v) ? v.First() : null);
            if (IfNoneMatch.Count == 1)
            {
                var ok = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                    { "tag_name": "v9.0.0", "draft": false, "prerelease": false,
                      "html_url": "https://github.com/gs-applabs/OpsisNewsCrawler/releases/tag/v9.0.0", "assets": [] }
                    """)
                };
                ok.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"abc\"");
                return Task.FromResult(ok);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified));
        }
    }

    [Fact]
    public async Task SecondCheckSendsTheEtagAndAcceptsA304()
    {
        UpdateChecker.ResetCache();
        var h = new Handler();
        var first = await UpdateChecker.CheckAsync(new Version(0, 1), default, h);
        var second = await UpdateChecker.CheckAsync(new Version(0, 1), default, h);
        Assert.Equal(new Version(9, 0, 0), first!.Version);
        Assert.Equal(new Version(9, 0, 0), second!.Version);       // answered from the remembered release
        Assert.Null(h.IfNoneMatch[0]);
        Assert.Equal("\"abc\"", h.IfNoneMatch[1]);
        UpdateChecker.ResetCache();
    }

    private sealed class InvalidThenValidHandler : HttpMessageHandler
    {
        public readonly List<string?> Seen = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen.Add(request.Headers.TryGetValues("If-None-Match", out var value) ? value.First() : null);
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(Seen.Count == 1 ? "not-json" :
                    """{"tag_name":"v9.0.0","html_url":"https://github.com/gs-applabs/OpsisNewsCrawler/releases/tag/v9.0.0","assets":[]}""")
            };
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(Seen.Count == 1 ? "\"bad\"" : "\"good\"");
            return Task.FromResult(response);
        }
    }

    [Fact]
    public async Task InvalidMetadataCannotPoisonTheConditionalRequestCache()
    {
        UpdateChecker.ResetCache();
        try
        {
            using var handler = new InvalidThenValidHandler();
            await Assert.ThrowsAsync<HttpRequestException>(() => UpdateChecker.CheckAsync(new Version(0,1), default, handler));
            Assert.Equal(new Version(9,0,0), (await UpdateChecker.CheckAsync(new Version(0,1), default, handler))!.Version);
            Assert.All(handler.Seen, value => Assert.Null(value));
        }
        finally { UpdateChecker.ResetCache(); }
    }

    [Fact]
    public void ReleaseAssetsMustMatchExactTagAndFilename()
    {
        const string prefix = "https://github.com/gs-applabs/OpsisNewsCrawler/releases/download/";
        Assert.True(UpdateChecker.IsReleaseAssetUrl(prefix + "v9.0.0/OpsisNewsCrawler-Setup.exe", "v9.0.0", "OpsisNewsCrawler-Setup.exe"));
        Assert.False(UpdateChecker.IsReleaseAssetUrl(prefix + "v8.0.0/OpsisNewsCrawler-Setup.exe", "v9.0.0", "OpsisNewsCrawler-Setup.exe"));
        Assert.False(UpdateChecker.IsReleaseAssetUrl(prefix + "v9.0.0/OpsisNewsCrawler-Setup.exe?x=1", "v9.0.0", "OpsisNewsCrawler-Setup.exe"));
    }
}
