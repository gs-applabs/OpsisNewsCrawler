using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Windows;
using Xunit;

namespace OpsisNewsCrawler.Plugin.Tests;

public sealed class AiGatewayPermissionTests
{
    [Fact] public void GatewayIsUsedOnlyAfterPermissionAndTheTokenIsNeverStoredAsText()
    {
        var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "config.json");
        var token = new string('B', 64);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var host = new TickerHost(path, null, hostedByOpsis: true, languageFollowsHost: true);
                Assert.Equal(AiRouteKind.None, host.AiRoute().Kind);
                Assert.False(host.ConfigureAiGateway(8420, "not-a-token"));
                Assert.False(host.ConfigureAiGateway(0, token));
                Assert.False(host.Config.AiGatewayEnabled);
                Assert.True(host.ConfigureAiGateway(8420, "  " + token + " "));
                var route = host.AiRoute();
                Assert.Equal((AiRouteKind.KombosGateway, token), (route.Kind, route.Secret));
                Assert.DoesNotContain(token, File.ReadAllText(path));
                Assert.True(AppConfig.Load(path).AiGatewayEnabled);
                host.DisableAiGateway();
                Assert.Equal(AiRouteKind.None, host.AiRoute().Kind);
                Assert.NotEqual(route.Fingerprint, host.AiRoute().Fingerprint);
                Assert.Equal("", AppConfig.Load(path).AiGatewayTokenProtected);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        try { Assert.True(failure is null, failure?.ToString()); }
        finally { Directory.Delete(folder, true); }
    }
}
