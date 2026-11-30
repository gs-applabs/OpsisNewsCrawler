using System.Windows.Forms;
using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Windows;
using Xunit;

namespace OpsisNewsCrawler.Plugin.Tests;

/// <summary>Smoke test: the new 0.29.0 windows can be built and driven without a desktop session (not a visual check).</summary>
public sealed class Forms029Tests
{
    private static void OnSta(Action action)
    {
        Exception? error = null;
        var t = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }

    [Fact]
    public void FocusReaderAndSourceComparisonBuildForNormalAndEmptyInput() => OnSta(() =>
    {
        var now = DateTimeOffset.UtcNow;
        var items = new[]
        {
            new NewsItem("First headline of the story", "https://a.example/1", "A", now, new string('x', 3000)),
            new NewsItem("Second headline of the story", "https://b.example/2", "B", now.AddHours(-1))
        };
        using (var reader = new FocusReaderForm(items, 99)) { reader.CreateControl(); Assert.True(reader.Controls.Count >= 4); }
        using (var empty = new FocusReaderForm(Array.Empty<NewsItem>())) empty.CreateControl();
        var cluster = new StoryCluster(items[0].Url, items[0].Title, now, items, 2);
        using var compare = new P3EvidenceForm(cluster);
        compare.CreateControl();
        Assert.True(compare.Controls.Count >= 3);
    });
    [Fact]
    public void YahooSearchCancelsOnQueryChangeAndDiscardsOldResult() => OnSta(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-yahoo-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var originalEnabled = YahooAccess.Enabled;
        try
        {
            var cfg = Path.Combine(dir, "config.json");
            new AppConfig { HistoryFromYahoo = false, BarsEnabled = false, CheckForUpdates = false }.Save(cfg);
            using var host = new TickerHost(cfg);
            using var panel = new SettingsPanel(host, false);
            using var form = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-4000, 0), ClientSize = new System.Drawing.Size(1100, 700) };
            form.Controls.Add(panel);
            form.Show();
            panel.SelectPage("markets");
            Application.DoEvents();
            object Field(string name) => typeof(SettingsPanel).GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(panel)!;
            var toggle = Field("yahooHistory");
            toggle.GetType().GetProperty("Checked")!.SetValue(toggle, true);
            var box = Field("yahooSearch");
            var value = box.GetType().GetProperty("Value")!;
            value.SetValue(box, "gold");
            var complete = new TaskCompletionSource<IReadOnlyList<YahooHit>>();
            CancellationToken observed = default;
            var pending = panel.RunYahooSearchAsync((_, token) => { observed = token; return complete.Task; });
            Assert.True(observed.CanBeCanceled);
            Assert.False(YahooAccess.Enabled); // manual request must not enable global background work
            value.SetValue(box, "silver");
            Assert.True(observed.IsCancellationRequested);
            var status = (Label)Field("yahooStatus");
            var expected = status.Text;
            complete.SetResult(new[] { new YahooHit("OLD", "obsolete", "EQUITY", "test") });
            for (int i = 0; i < 50 && !pending.IsCompleted; i++) { Application.DoEvents(); Thread.Sleep(10); }
            Assert.True(pending.IsCompletedSuccessfully);
            Assert.Equal(expected, status.Text);
            Assert.DoesNotContain((List<YahooHit>)Field("yahooHits"), h => h.Symbol == "OLD");
            form.Close();
        }
        finally { YahooAccess.Enabled = originalEnabled; try { Directory.Delete(dir, true); } catch (IOException) { } }
    });

    [Fact]
    public void UiRequestSlotCancelsOldGenerationWithoutCompletingNewOne()
    {
        var slot = new UiRequestSlot();
        using var first = slot.Start();
        Assert.True(slot.IsCurrent(first));
        using var second = slot.Start();
        Assert.True(first.IsCancellationRequested);
        Assert.False(slot.Complete(first));
        Assert.True(slot.IsCurrent(second));
        Assert.True(slot.Cancel());
        Assert.True(second.IsCancellationRequested);
        Assert.False(slot.Busy);
        Assert.False(slot.Complete(second));
    }

    [Fact]
    public void GeoSearchDiscardsLateResultAfterLeavingWeatherPage() => OnSta(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-geo-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cfg = Path.Combine(dir, "config.json");
            new AppConfig { HistoryFromYahoo = false, BarsEnabled = false, CheckForUpdates = false }.Save(cfg);
            using var host = new TickerHost(cfg);
            using var panel = new SettingsPanel(host, false);
            using var form = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-4000, 0), ClientSize = new System.Drawing.Size(1100, 700) };
            form.Controls.Add(panel);
            form.Show();
            Assert.True(panel.SelectPage("weather"));
            Application.DoEvents();
            object Field(string name) => typeof(SettingsPanel).GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(panel)!;
            var box = Field("geoQuery");
            box.GetType().GetProperty("Value")!.SetValue(box, "Athens");
            var complete = new TaskCompletionSource<IReadOnlyList<GeoPlace>>();
            CancellationToken observed = default;
            var pending = panel.RunGeoSearchAsync((_, token) => { observed = token; return complete.Task; });
            Assert.True(observed.CanBeCanceled);
            Assert.True(panel.SelectPage("help"));
            Assert.True(observed.IsCancellationRequested);
            complete.SetResult(new[] { new GeoPlace("obsolete", null, null, null, "", 37.98, 23.72) });
            PumpUntil(pending);
            Assert.DoesNotContain((List<GeoPlace>)Field("geoHits"), p => p.Name == "obsolete");
            form.Close();
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    });

    [Fact]
    public void AiConsentRevocationDiscardsLateReplyAndDirectDisposeCancelsNextRequest() => OnSta(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-ai-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cfg = Path.Combine(dir, "config.json");
            new AppConfig { HistoryFromYahoo = false, BarsEnabled = false, CheckForUpdates = false,
                AiShareData = true, AiKeyProtected = SecretStore.Protect("test-key-not-a-real-credential") }.Save(cfg);
            using var host = new TickerHost(cfg);
            using var form = new AnalysisForm(host) { ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-4000, 0) };
            form.Show();
            form.ShowPage(4);
            Application.DoEvents();
            object Field(string name) => typeof(AnalysisForm).GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(form)!;
            var box = Field("question");
            var value = box.GetType().GetProperty("Value")!;
            value.SetValue(box, "old-private-context");
            var old = new TaskCompletionSource<string>();
            CancellationToken first = default;
            var pending = form.SendAsync((_, _, _, history, ct) =>
            { first = ct; Assert.Single(history); return old.Task; });
            Assert.True(first.CanBeCanceled);
            var share = Field("shareData");
            share.GetType().GetProperty("Checked")!.SetValue(share, false);
            Assert.True(first.IsCancellationRequested);
            old.SetResult("obsolete-private-reply");
            PumpUntil(pending);
            Assert.Empty((List<AiMessage>)Field("conversation"));
            Assert.DoesNotContain("obsolete-private-reply", ((TextBox)Field("transcript")).Text);
            value.SetValue(box, "new-question");
            var next = new TaskCompletionSource<string>();
            CancellationToken second = default;
            var pendingNext = form.SendAsync((_, _, _, history, ct) =>
            { second = ct; Assert.Single(history); Assert.Equal("new-question", history[0].Text); return next.Task; });
            Assert.True(second.CanBeCanceled);
            form.Dispose();
            Assert.True(second.IsCancellationRequested);
            next.SetResult("late-reply");
            PumpUntil(pendingNext);
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    });

    private static void PumpUntil(Task task)
    {
        for (int i = 0; i < 100 && !task.IsCompleted; i++) { Application.DoEvents(); Thread.Sleep(10); }
        Assert.True(task.IsCompletedSuccessfully);
    }

    [Fact]
    public void SettingsTimersFollowVisibleSelectedPage() => OnSta(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-page-timers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cfg = Path.Combine(dir, "config.json");
            new AppConfig { HistoryFromYahoo = false, BarsEnabled = false, CheckForUpdates = false }.Save(cfg);
            using var host = new TickerHost(cfg);
            using var panel = new SettingsPanel(host, false);
            using var form = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-4000, 0), ClientSize = new System.Drawing.Size(1100, 700) };
            form.Controls.Add(panel);
            form.Show();
            Assert.True(panel.SelectPage("general"));
            Assert.Equal((false, true, false), panel.ActivePageTimers);
            Assert.Equal((false, false), panel.PreparedMarketLists);
            panel.LoadFromConfig();
            Assert.Equal((false, false), panel.PreparedMarketLists);
            Assert.True(panel.SelectPage("position"));
            Assert.Equal((true, false, false), panel.ActivePageTimers);
            Assert.True(panel.SelectPage("markets"));
            Assert.Equal((false, false, true), panel.ActivePageTimers);
            Assert.Equal((true, true), panel.PreparedMarketLists);
            Assert.True(panel.SelectPage("weather"));
            Assert.Equal((false, false, false), panel.ActivePageTimers);
            panel.LoadFromConfig();
            Assert.Equal((false, true), panel.PreparedMarketLists);
            Assert.True(panel.SelectPage("markets"));
            Assert.Equal((true, true), panel.PreparedMarketLists);
            panel.Hide();
            Assert.Equal((false, false, false), panel.ActivePageTimers);
            form.Close();
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    });



    [Fact]
    public void WorldCatalogPopulatesOnlyAfterWeatherPageIsSelected() => OnSta(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-world-demand-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cfg = Path.Combine(dir, "config.json");
            new AppConfig { HistoryFromYahoo = false, BarsEnabled = false, CheckForUpdates = false }.Save(cfg);
            using var host = new TickerHost(cfg);
            using var panel = new SettingsPanel(host, false);
            using var form = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-4000, 0), ClientSize = new System.Drawing.Size(1100, 700) };
            form.Controls.Add(panel);
            form.Show();
            Assert.True(panel.SelectPage("general"));
            Assert.False(panel.WorldBrowserLoaded);
            panel.LoadFromConfig();
            Assert.False(panel.WorldBrowserLoaded);
            Assert.True(panel.SelectPage("weather"));
            Assert.True(panel.WorldBrowserLoaded);
            Assert.True(panel.SelectPage("general"));
            Assert.True(panel.WorldBrowserLoaded);
            form.Close();
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    });

    [Fact]
    public void AboutContentIsMaterializedOnlyOnRequestedSection() => OnSta(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-about-demand-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cfg = Path.Combine(dir, "config.json");
            new AppConfig { HistoryFromYahoo = false, BarsEnabled = false, CheckForUpdates = false }.Save(cfg);
            using var host = new TickerHost(cfg);
            using var panel = new SettingsPanel(host, false);
            using var form = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-4000, 0), ClientSize = new System.Drawing.Size(1100, 700) };
            form.Controls.Add(panel);
            form.Show();
            Assert.True(panel.SelectPage("general"));
            Assert.False(panel.IsAboutSectionLoaded("instructions"));
            Assert.False(panel.IsAboutSectionLoaded("license"));
            Assert.False(panel.IsAboutSectionLoaded("history"));
            Assert.True(panel.SelectPage("history"));
            Assert.True(panel.IsAboutSectionLoaded("history"));
            Assert.False(panel.IsAboutSectionLoaded("instructions"));
            Assert.False(panel.IsAboutSectionLoaded("license"));
            Assert.True(panel.SelectPage("license"));
            Assert.True(panel.IsAboutSectionLoaded("license"));
            Assert.True(panel.SelectPage("instructions"));
            Assert.True(panel.IsAboutSectionLoaded("instructions"));
            form.Close();
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    });

}
