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
    public void CalendarToolbarKeepsNavigationAndFiltersAvailableAtMinimumSize() => OnSta(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-calendar-layout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cfg = Path.Combine(dir, "config.json");
            var now = DateTimeOffset.UtcNow;
            var config = new AppConfig { BarsEnabled = false, CheckForUpdates = false, HistoryFromYahoo = false };
            config.EconomicEvents = new()
            {
                new EconomicEvent("macro","Macro","GR",now.AddDays(1),"Fixture") {Category="macro"},
                new EconomicEvent("result","Result","GR",now.AddDays(1),"Fixture") {Category="results"}
            };
            config.Save(cfg);
            using var host = new TickerHost(cfg);
            using var form = new P2InsightsForm(host) { ShowInTaskbar=false, StartPosition=FormStartPosition.Manual,
                Location=new System.Drawing.Point(-4000,0), Size=new System.Drawing.Size(720,460) };
            object Field(string name) => typeof(P2InsightsForm).GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(form)!;
            void Select(string name,int index)
            {
                var control=Field(name);
                control.GetType().GetProperty("SelectedIndex")!.SetValue(control,index);
                Application.DoEvents();
            }
            form.Show(); Application.DoEvents();
            var toolbar=(FlowLayoutPanel)Field("bar");
            Assert.True(toolbar.AutoScroll);
            Assert.Same(Field("views"),toolbar.Controls[0]);
            Assert.False(((Control)Field("corporateCalendar")).Visible);
            Select("views",4);
            Assert.True(((Control)Field("corporateCalendar")).Visible);
            Assert.True(((Control)Field("backupCalendar")).Visible);
            Assert.False(((Control)Field("exportWeekly")).Visible);
            Select("calendarCategory",1);
            Assert.Equal("result",Assert.Single((List<EconomicEvent>)Field("displayedEvents")).Id);
            Select("calendarCategory",4);
            Assert.Equal("macro",Assert.Single((List<EconomicEvent>)Field("displayedEvents")).Id);
            toolbar.ScrollControlIntoView((Control)Field("backupCalendar"));
            Assert.True(toolbar.ClientRectangle.IntersectsWith(((Control)Field("backupCalendar")).Bounds));
            Select("views",0);
            Assert.False(((Control)Field("backupCalendar")).Visible);
            Assert.True(((Control)Field("exportWeekly")).Visible);
            form.Close();
        }
        finally { try { Directory.Delete(dir,true); } catch(IOException) { } }
    });

    [Fact]
    public void IndicatorChartSelectsOneSeriesAndRetainsEvidenceRows() => OnSta(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-indicator-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cfg = Path.Combine(dir, "config.json");
            new AppConfig { BarsEnabled=false, CheckForUpdates=false, HistoryFromYahoo=false }.Save(cfg);
            using var host = new TickerHost(cfg);
            using var form = new AnalyticsForm(host) { ShowInTaskbar=false, StartPosition=FormStartPosition.Manual,
                Location=new System.Drawing.Point(-4000,0), Size=new System.Drawing.Size(850,600) };
            var flags=System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            object Field(string name)=>typeof(AnalyticsForm).GetField(name,flags)!.GetValue(form)!;
            var rows=new EconomicObservation[] {
                new(EconomicCalendar.BlsCpiSeries,new DateOnly(2026,1,1),300,"index (1982–84=100)",""),
                new(EconomicCalendar.BlsCpiSeries,new DateOnly(2026,3,1),302,"index (1982–84=100)",""),
                new(EconomicCalendar.EurostatInflationSeries,new DateOnly(2026,3,1),2.1m,"%","p")
            };
            typeof(AnalyticsForm).GetField("observations",flags)!.SetValue(form,rows);
            form.Show(); Application.DoEvents();
            var view=Field("views");
            view.GetType().GetProperty("SelectedIndex")!.SetValue(view,13);
            Application.DoEvents();
            Assert.True(((Control)Field("canvas")).Visible);
            Assert.Equal(2,((ListView)Field("lines")).Items.Count);
            var selector=Field("indicatorSeries");
            selector.GetType().GetProperty("SelectedIndex")!.SetValue(selector,2);
            Application.DoEvents();
            Assert.Equal(EconomicCalendar.EurostatInflationSeries,Assert.Single((IReadOnlyList<EconomicObservation>)Field("indicatorChart")).SeriesId);
            Assert.Single(((ListView)Field("lines")).Items.Cast<ListViewItem>());
            var chart=(Panel)Field("canvas");
            using var bitmap=new System.Drawing.Bitmap(Math.Max(1,chart.Width),Math.Max(1,chart.Height));
            chart.DrawToBitmap(bitmap,chart.ClientRectangle);
            view.GetType().GetProperty("SelectedIndex")!.SetValue(view,0);
            Application.DoEvents();
            Assert.False(((Control)selector).Visible);
            form.Close();
        }
        finally { try { Directory.Delete(dir,true); } catch(IOException) { } }
    });

    [Fact]
    public void CorporateProviderBudgetIsAtomicAndRefusalSurvivesWindowReopen()
    {
        var now=new DateTimeOffset(2026,12,2,12,0,0,TimeSpan.Zero);
        var earnings=new P2InsightsForm.CorporateRequestBudget(TimeSpan.FromHours(1));
        var dividends=new P2InsightsForm.CorporateRequestBudget(TimeSpan.FromMinutes(1));
        var accepted=0;
        Parallel.For(0,32,_=>{if(earnings.TryReserve(now))Interlocked.Increment(ref accepted);});
        Assert.Equal(1,accepted);
        Assert.False(earnings.CanReserve(now.AddMinutes(59)));
        Assert.True(earnings.TryReserve(now.AddHours(1)));
        Assert.True(dividends.TryReserve(now));
        Assert.False(dividends.TryReserve(now.AddSeconds(59)));
        Assert.True(dividends.TryReserve(now.AddMinutes(1)));
        earnings.Refuse();
        Assert.True(earnings.IsRefused);
        Assert.False(earnings.TryReserve(now.AddDays(365)));
        Assert.True(dividends.TryReserve(now.AddMinutes(2)));
        Assert.False(dividends.IsRefused);
    }

    [Fact]
    public void CalendarAutoRefreshTimerExistsOnlyForVisibleOptInView() => OnSta(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-calendar-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cfg = Path.Combine(dir, "config.json");
            new AppConfig { BarsEnabled = false, CheckForUpdates = false, HistoryFromYahoo = false }.Save(cfg);
            using var host = new TickerHost(cfg);
            using var form = new P2InsightsForm(host) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-4000, 0) };
            object? Field(string name) => typeof(P2InsightsForm).GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(form);
            void Select(string name, int index)
            {
                var control = Field(name)!;
                control.GetType().GetProperty("SelectedIndex")!.SetValue(control, index);
                Application.DoEvents();
            }
            form.Show(); Application.DoEvents();
            Assert.Null(Field("calendarTimer"));
            Select("views", 4);
            Assert.Null(Field("calendarTimer"));
            Select("calendarAuto", 3);
            var timer = Assert.IsType<System.Windows.Forms.Timer>(Field("calendarTimer"));
            Assert.True(timer.Enabled);
            Assert.Equal(3600000, timer.Interval);
            Select("calendarAuto", 0);
            Assert.Null(Field("calendarTimer"));
            Select("calendarAuto", 1);
            Assert.NotNull(Field("calendarTimer"));
            Select("views", 0);
            Assert.Null(Field("calendarTimer"));
            Select("views", 4);
            Assert.NotNull(Field("calendarTimer"));
            form.Hide(); Application.DoEvents();
            Assert.Null(Field("calendarTimer"));
            form.Show(); Application.DoEvents();
            Assert.NotNull(Field("calendarTimer"));
            Select("calendarAuto",3);
            // Refusal must stop only the affected provider; no network needed for the lifecycle test.
            var block=typeof(P2InsightsForm).GetMethod("BlockScheduleProvider",System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            block.Invoke(form,new object[]{false});
            Assert.False(((Control)Field("onlineCalendar")!).Enabled);
            Assert.True(((Control)Field("eurostatCalendar")!).Enabled);
            Assert.NotNull(Field("calendarTimer"));
            Select("calendarAuto",1);
            Assert.Null(Field("calendarTimer"));
            Select("calendarAuto",3);
            Assert.NotNull(Field("calendarTimer"));
            block.Invoke(form,new object[]{true});
            Assert.False(((Control)Field("eurostatCalendar")!).Enabled);
            Assert.True(((Control)Field("corporateCalendar")!).Enabled);
            Assert.Null(Field("calendarTimer"));
            Select("calendarAuto",4);
            Assert.NotNull(Field("calendarTimer"));
            Select("calendarAuto",5);
            Assert.NotNull(Field("calendarTimer")); // dividends remain when macro providers refuse
            var next=typeof(P2InsightsForm).GetMethod("NextAutomaticDividendDay",System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var today=new DateOnly(2026,12,2);
            for(var i=0;i<8;i++)Assert.Equal(today.AddDays(i%7),(DateOnly)next.Invoke(form,new object[]{today})!);
            Assert.Equal(today.AddDays(1),(DateOnly)next.Invoke(form,new object[]{today.AddDays(1)})!);
            typeof(P2InsightsForm).GetMethod("BlockDividendProvider",System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(form,null);
            Assert.False(((Control)Field("corporateCalendar")!).Enabled);
            Assert.Null(Field("calendarTimer"));
            // Inject a typed personal-only preview (no external request).
            var flags=System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(P2InsightsForm).GetField("personalEarningsEnabled",flags)!.SetValue(form,true);
            typeof(P2InsightsForm).GetField("personalEstimates",flags)!.SetValue(form,new[]{new PersonalEarningsEstimate("TEST",DateOnly.FromDateTime(DateTime.Today).AddDays(1))});
            typeof(P2InsightsForm).GetMethod("ConfigureCalendarTimer",flags)!.Invoke(form,null);
            Assert.NotNull(Field("calendarTimer"));
            var view=Assert.IsAssignableFrom<IReadOnlyList<EconomicEvent>>(typeof(P2InsightsForm).GetMethod("DisplayCalendarEvents",flags)!.Invoke(form,null));
            var stored=Assert.IsAssignableFrom<IReadOnlyList<EconomicEvent>>(typeof(P2InsightsForm).GetMethod("SelectedCalendarEvents",flags)!.Invoke(form,null));
            Assert.Contains(view,e=>e.Id.StartsWith("xoomar-personal-",StringComparison.Ordinal));
            Assert.DoesNotContain(stored,e=>e.Id.StartsWith("xoomar-personal-",StringComparison.Ordinal));
            Assert.DoesNotContain(host.Config.EconomicEvents,e=>e.Id.StartsWith("xoomar-personal-",StringComparison.Ordinal));
            form.Hide(); Application.DoEvents();
            Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<PersonalEarningsEstimate>>(Field("personalEstimates")));
            Assert.False((bool)Field("personalEarningsEnabled")!);
            Assert.Null(Field("calendarTimer"));
            form.Close(); Application.DoEvents();
            Assert.Null(Field("calendarTimer"));
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    });

}
