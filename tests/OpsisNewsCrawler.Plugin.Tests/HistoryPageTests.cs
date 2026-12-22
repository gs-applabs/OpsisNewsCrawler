using System.Reflection;
using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Plugin.Abstractions;
using OpsisNewsCrawler.Windows;
using Xunit;

namespace OpsisNewsCrawler.Plugin.Tests;

/// <summary>The "History flow" page of the settings with a feed that a plugin registered: it lists the feed, previews its lines, switches it off and puts it in a bar.</summary>
[Collection("plugin-feeds")]
public class HistoryPageTests
{
    private static T Field<T>(object o, string name) => (T)o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(o)!;

    private static void OnSta(Action action)
    {
        Exception? error = null;
        var t = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        Assert.True(t.Join(60000), "timeout");
        if (error is not null) throw new Exception("failed on the UI thread", error);
    }

    [Fact]
    public void ARegisteredFeedIsListedPreviewedSwitchedOffAndPutInTheMainBar()
    {
        var dir = Path.Combine(Path.GetTempPath(), "opsis-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var items = new List<PluginFeedItem>();
        PluginFeeds.Register(new PluginFeed("san-simera-test", "Σαν σήμερα (τεστ)", "On this day (test)", () => items.ToList()));
        try
        {
            OnSta(() =>
            {
                Application.EnableVisualStyles();
                using var host = new TickerHost(Path.Combine(dir, "config.json"));
                using var panel = new SettingsPanel(host, showCloseButton: false);
                using var form = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 0), ClientSize = new Size(1180, 760), ShowInTaskbar = false };
                panel.Dock = DockStyle.Fill;
                form.Controls.Add(panel);
                form.Show();
                Application.DoEvents();
                panel.LoadFromConfig();
                Assert.True(panel.SelectPage("historyFeed"));
                Application.DoEvents();

                var list = Field<Control>(panel, "historyList");
                var preview = Field<Control>(panel, "historyPreview");
                var status = Field<Label>(panel, "historyStatus");
                var used = Field<Label>(panel, "historyUsed");
                Assert.Equal(1, (int)list.GetType().GetProperty("Items")!.GetValue(list)!.GetType().GetProperty("Count")!.GetValue(list.GetType().GetProperty("Items")!.GetValue(list))!);
                // the plugin has not filled its feed yet: the page says so instead of showing an empty list
                Assert.Equal(Loc.T("history.loading"), status.Text);

                // the feed is filled (in the background, a few seconds after the plugin started) and announces it
                items.Add(new PluginFeedItem("1969: first line"));
                items.Add(new PluginFeedItem("1821: second line", "https://example.com"));
                typeof(PluginFeeds).GetMethod("Register")!.Invoke(null, new object[] { PluginFeeds.Find("san-simera-test")! });
                for (var i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(20); }
                Assert.Equal(2, ((System.Collections.ICollection)preview.GetType().GetProperty("Items")!.GetValue(preview)!).Count);
                Assert.Contains("2", status.Text);
                Assert.Equal(Loc.T("history.notUsed"), used.Text);

                // switch it off: the setting is saved
                var checkedField = list.GetType().GetMethod("SetChecked")!;
                checkedField.Invoke(list, new object[] { 0, false });
                var raise = list.GetType().GetField("ItemChecked", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(list) as Delegate;
                raise!.DynamicInvoke(0, false);
                panel.FlushPendingChanges();
                Assert.Contains("san-simera-test", host.Config.DisabledPluginFeeds);

                // Re-enable and exercise the real destination selector and button.
                raise.DynamicInvoke(0, true);
                void Place(int index)
                {
                    var selector = Field<Control>(panel, "historyPlacement");
                    selector.GetType().GetProperty("SelectedIndex")!.SetValue(selector, index);
                    var button = Field<Control>(panel, "historyAddToBar");
                    typeof(Control).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(button, new object[] { EventArgs.Empty });
                    panel.FlushPendingChanges();
                }
                const string spec = "feed:san-simera-test";
                Place(2);
                Assert.DoesNotContain("san-simera-test", host.Config.DisabledPluginFeeds);
                Assert.Equal(spec, host.Config.MainSlotB);
                Assert.Contains(Loc.T("card.mainBar"), used.Text);
                Place(1);
                Assert.Equal(spec, host.Config.MainSlotA);
                Assert.NotEqual(spec, host.Config.MainSlotB);
                Place(0);
                Assert.Equal(spec, host.Config.MainSlotA);
                Assert.Equal("", host.Config.MainSlotB);
                Place(4);
                Assert.Equal(spec, host.Config.SecondSlotA);
                Place(6);
                Assert.Equal(spec, host.Config.MiniSlotA);
                Assert.Equal("", host.Config.MiniSlotB);
                form.Close();
            });
        }
        finally
        {
            PluginFeeds.Unregister("san-simera-test");
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }
    [Fact]
    public void HistoryPreviewDoesNotCallPluginUntilPageSelected() => OnSta(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-history-demand-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var key = "test-demand-" + Guid.NewGuid().ToString("N");
        int calls = 0;
        try
        {
            OpsisNewsCrawler.Plugin.Abstractions.PluginFeeds.Register(
                new OpsisNewsCrawler.Plugin.Abstractions.PluginFeed(key, "Test", "Test", () =>
                {
                    calls++;
                    return new[] { new OpsisNewsCrawler.Plugin.Abstractions.PluginFeedItem("Test line", null) };
                }));
            var cfg = Path.Combine(dir, "config.json");
            new AppConfig { HistoryFromYahoo = false, BarsEnabled = false, CheckForUpdates = false }.Save(cfg);
            using var host = new TickerHost(cfg);
            using var panel = new SettingsPanel(host, false);
            using var form = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-4000, 0), ClientSize = new System.Drawing.Size(1100, 700) };
            form.Controls.Add(panel);
            form.Show();
            panel.SelectPage("general");
            Application.DoEvents();
            Assert.Equal(0, calls);
            panel.SelectPage("historyFeed");
            object Field(string name) => typeof(SettingsPanel).GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(panel)!;
            var feeds = (List<OpsisNewsCrawler.Plugin.Abstractions.PluginFeed>)Field("historyFeeds");
            var list = Field("historyList");
            list.GetType().GetProperty("SelectedIndex")!.SetValue(list, feeds.FindIndex(f => f.Key == key));
            Assert.True(calls > 0);
            panel.SelectPage("general");
            var before = calls;
            panel.LoadFromConfig();
            Assert.Equal(before, calls);
            form.Close();
        }
        finally
        {
            OpsisNewsCrawler.Plugin.Abstractions.PluginFeeds.Unregister(key);
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    });

}
