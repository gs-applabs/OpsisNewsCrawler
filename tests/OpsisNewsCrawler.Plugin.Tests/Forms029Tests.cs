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
    public void EntityChartHitTestUsesScrolledActualRows()
    {
        var area=new System.Drawing.Rectangle(0,0,320,180);
        Assert.Equal(0,AnalyticsForm.EntityIndexAt(area,60,0,3,new System.Drawing.Point(20,8)));
        Assert.Equal(1,AnalyticsForm.EntityIndexAt(area,60,-60,3,new System.Drawing.Point(20,8)));
        Assert.Equal(-1,AnalyticsForm.EntityIndexAt(area,60,0,3,new System.Drawing.Point(4,20)));
        Assert.Equal(-1,AnalyticsForm.EntityIndexAt(area,60,0,1,new System.Drawing.Point(20,80)));
        Assert.Equal(-1,AnalyticsForm.EntityIndexAt(area,60,0,0,new System.Drawing.Point(20,20)));
        Assert.Equal(-1,AnalyticsForm.EntityIndexAt(area,60,0,3,new System.Drawing.Point(20,65)));
        Assert.False(AnalyticsForm.IsEntityRow(0,0));
        Assert.False(AnalyticsForm.IsEntityRow(-1,3));
        Assert.False(AnalyticsForm.IsEntityRow(3,3));
        Assert.True(AnalyticsForm.IsEntityRow(2,3));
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
        using (var reader = new FocusReaderForm(items, 99))
        {
            reader.CreateControl();
            var scroll = Assert.IsType<Panel>(Assert.Single(reader.Controls.Find("StoryScroll", true)));
            var title = Assert.IsType<Label>(Assert.Single(reader.Controls.Find("StoryTitle", true)));
            var summary = Assert.IsType<Label>(Assert.Single(reader.Controls.Find("StorySummary", true)));
            Assert.True(scroll.AutoScroll); Assert.True(title.AutoSize); Assert.True(summary.AutoSize);
            Assert.Equal(items[1].Title, title.Text);
            var previous = Assert.Single(reader.Controls.Find("StoryPrevious", true));
            var next = Assert.Single(reader.Controls.Find("StoryNext", true));
            var open = Assert.Single(reader.Controls.Find("StoryOpen", true));
            Assert.True(previous.Enabled); Assert.False(next.Enabled); Assert.True(open.Enabled);
            typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(reader, new object[] { new KeyEventArgs(Keys.Left) });
            Assert.Equal(items[0].Title, title.Text);
            Assert.False(previous.Enabled); Assert.True(next.Enabled);
            Assert.Equal(new string('x', 1500) + "…", summary.Text);
        }
        using (var empty = new FocusReaderForm(Array.Empty<NewsItem>()))
        {
            empty.CreateControl();
            foreach (var name in new[] { "StoryPrevious", "StoryNext", "StoryOpen" })
                Assert.False(Assert.Single(empty.Controls.Find(name, true)).Enabled);
        }
        var cluster = new StoryCluster(items[0].Url, items[0].Title, now, items, 2);
        using var compare = new P3EvidenceForm(cluster);
        compare.CreateControl();
        Assert.True(compare.Controls.Count >= 3);
    });
    [Fact]
    public void EvidenceSplitControlRequiresSubsetAndUsesActualSelectionInRtl() => OnSta(() =>
    {
        var previous=Loc.Language;
        try
        {
            Loc.SetLanguage("ar");
            var now=DateTimeOffset.UtcNow;
            var reports=new[]{
                new NewsItem("First report","https://example.org/a","A",now),
                new NewsItem("Second report","https://example.net/b","B",now.AddMinutes(-1))
            };
            var cluster=new StoryCluster(reports[0].Url,reports[0].Title,now,reports,2);
            IReadOnlyList<NewsItem>? selected=null;
            using var form=new P3EvidenceForm(cluster,rows=>{selected=rows;return true;})
                {ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new System.Drawing.Point(-4000,0)};
            form.Show();Application.DoEvents();
            var list=Assert.IsType<ListView>(Assert.Single(form.Controls.Find("story-evidence-reports",true)));
            var button=Assert.Single(form.Controls.Find("story-evidence-split",true));
            Assert.True(form.RightToLeftLayout);
            Assert.True(list.RightToLeftLayout);
            Assert.Equal(2,list.Groups.Count);
            var distribution=Assert.IsType<FlowLayoutPanel>(Assert.Single(form.Controls.Find("story-evidence-publishers",true)));
            Assert.Equal(2,distribution.Controls.Count);
            var publisherButtons=distribution.Controls.Find("story-evidence-publisher-select",true)
                .Select(c=>Assert.IsType<Button>(c)).ToArray();
            Assert.Equal(2,publisherButtons.Length);
            Assert.All(publisherButtons,b=>{Assert.True(b.TabStop);Assert.False(string.IsNullOrWhiteSpace(b.AccessibleName));});
            publisherButtons[0].PerformClick();Application.DoEvents();
            Assert.Single(list.SelectedIndices.Cast<int>());
            list.SelectedIndices.Clear();Application.DoEvents();
            Assert.Equal(Loc.T("storyR5.split"),button.Text);
            Assert.False(button.Enabled);
            list.Items[0].Selected=true;Application.DoEvents();
            Assert.True(button.Enabled);
            list.Items[1].Selected=true;Application.DoEvents();
            Assert.False(button.Enabled);
            list.Items[0].Selected=false;Application.DoEvents();
            Assert.True(button.Enabled);
            typeof(Control).GetMethod("OnClick",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!
                .Invoke(button,new object[]{EventArgs.Empty});
            Assert.NotNull(selected);
            Assert.Equal(reports[1],Assert.Single(selected!));
            form.Close();
        }
        finally {Loc.SetLanguage(previous);}
    });

    [Fact]
    public void EvidenceOriginButtonSelectsOnlyAdmittedReportsAndSplitRejectsDuplicateOnlyRemainder() => OnSta(() =>
    {
        var previous=Loc.Language;
        try
        {
            Loc.SetLanguage("ar");
            var now=DateTimeOffset.UtcNow;
            var a=new NewsItem("Reuters report A","https://example.org/a","A",now);
            var b=new NewsItem("Reuters report B","https://example.net/b","B",now);
            var cluster=new StoryCluster("id","Example",now,new[]{a,b,a with {Url=a.Url+"#copy"}},2);
            using var form=new P3EvidenceForm(cluster,_=>throw new InvalidOperationException("Invalid split invoked"))
                {ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new System.Drawing.Point(-4000,0)};
            form.Show();Application.DoEvents();
            var list=Assert.IsType<ListView>(Assert.Single(form.Controls.Find("story-evidence-reports",true)));
            var button=Assert.Single(form.Controls.Find("story-evidence-split",true));
            var origin=Assert.IsType<Button>(Assert.Single(form.Controls.Find("story-evidence-origin-select",true)));
            Assert.True(origin.TabStop);Assert.False(string.IsNullOrWhiteSpace(origin.AccessibleName));
            Assert.Equal(2,list.Items.Count);
            origin.PerformClick();Application.DoEvents();
            Assert.Equal(new[]{0,1},list.SelectedIndices.Cast<int>().ToArray());
            Assert.False(button.Enabled);
            list.Items[0].Selected=false;Application.DoEvents();
            Assert.True(button.Enabled);
            form.Close();
        }
        finally{Loc.SetLanguage(previous);}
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
    public void PortfolioSelectionFollowsObjectIdentityNotOldRowIndex()
    {
        var a=new PortfolioPosition{Code="A"};
        var b=new PortfolioPosition{Code="B"};
        Assert.Equal(0,PortfolioForm.PositionIndex(new[]{b,a},b));
        Assert.Equal(1,PortfolioForm.PositionIndex(new[]{b,a},a));
        Assert.Equal(-1,PortfolioForm.PositionIndex(new[]{b},a));
        Assert.Equal(-1,PortfolioForm.PositionIndex(new[]{new PortfolioPosition{Code="A"}},a));
        Assert.Equal(-1,PortfolioForm.PositionIndex(new[]{a},null));
    }

    [Fact]
    public void CalendarDetailIncludesSourceFieldsWithoutInventingValues()
    {
        var entry=new EconomicEvent("fixture","Test","GR",DateTimeOffset.UtcNow,"Fixture",Actual:"3",Previous:"2")
            {Unit="%",Period="2026-Q3",Revised="1.8"};
        var detail=P2InsightsForm.CalendarDetail(entry,false);
        Assert.Contains("Actual: 3",detail);
        Assert.Contains("Forecast: —",detail);
        Assert.Contains("Unit: %",detail);
        Assert.Contains("Period: 2026-Q3",detail);
        Assert.Contains("Revision: 1.8",detail);
        Assert.Contains("Fixture",detail);
    }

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
            var lines=(ListView)Field("lines");
            lines.Items[0].Selected=true;
            Application.DoEvents();
            var details=(TextBox)Field("details");
            Assert.True(details.Visible);
            Assert.Contains("Macro",details.Text);
            typeof(P2InsightsForm).GetMethod("Reload",System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(form,null);
            Assert.Single(lines.SelectedItems.Cast<ListViewItem>());
            Assert.Contains("Macro",details.Text);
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
    public void ComparedPeriodListsStoredCalendarEventsFromTheLocalCalendarOnly() => OnSta(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "crawler-period-events-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var gold = new QuoteInstrument(QuoteSource.Metals, "XAU", "XAU", "Χρυσός", "Gold", "$");
            var silver = new QuoteInstrument(QuoteSource.Metals, "XAG", "XAG", "Άργυρος", "Silver", "$");
            var cfg = Path.Combine(dir, "config.json");
            new AppConfig
            {
                BarsEnabled = false, CheckForUpdates = false, HistoryFromYahoo = false,
                Watchlist = new List<QuoteInstrument> { gold, silver },
                EconomicEvents = new List<EconomicEvent>
                {
                    new("in-period", "Inside the period", "US", new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero), "Fixture"),
                    new("before", "Before the period", "US", new DateTimeOffset(2026, 2, 1, 12, 0, 0, TimeSpan.Zero), "Fixture"),
                    new("after", "After the period", "US", new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero), "Fixture"),
                }
            }.Save(cfg);
            using var host = new TickerHost(cfg);
            foreach (var instrument in new[] { gold, silver })
            {
                var key = QuoteHistoryKeys.ResolveLegacySpot(instrument.StoreKey);
                for (var i = 0; i < 30; i++)
                {
                    var close = 100m + i + (instrument == gold ? 0m : 5m);
                    host.QuoteService.Store.RecordCandle(key, new DateOnly(2026, 3, 1).AddDays(i).ToString("yyyyMMdd"), close, close, close, close);
                }
            }
            using var form = new AnalyticsForm(host) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-4000, 0), Size = new System.Drawing.Size(850, 600) };
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            object Field(string name) => typeof(AnalyticsForm).GetField(name, flags)!.GetValue(form)!;
            form.Show(); Application.DoEvents();
            var view = Field("views");
            view.GetType().GetProperty("SelectedIndex")!.SetValue(view, 7);
            Application.DoEvents();
            var lines = (ListView)Field("lines");
            Assert.DoesNotContain(lines.Items.Cast<ListViewItem>(), i => i.Text == "Inside the period");

            var box = Field("benchmark");
            box.GetType().GetProperty("Value")!.SetValue(box, silver.StoreKey);
            Application.DoEvents();
            var names = lines.Items.Cast<ListViewItem>().Select(i => i.Text).ToArray();
            Assert.Contains(Loc.T("analyticsDetail.eventsPeriod", "2026-03-01", "2026-03-30"), names);
            Assert.Contains("Inside the period", names);
            Assert.DoesNotContain("Before the period", names);
            Assert.DoesNotContain("After the period", names);
            form.Close();
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    });

    [Fact]
    public void DrawdownChartSelectsStoredInstrumentAndRendersActualDates() => OnSta(() =>
    {
        var dir=Path.Combine(Path.GetTempPath(),"crawler-risk-ui-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var original=Loc.Language;
        try
        {
            var gold=new QuoteInstrument(QuoteSource.Metals,"XAU","XAU","Χρυσός","Gold","$");
            var silver=new QuoteInstrument(QuoteSource.Metals,"XAG","XAG","Άργυρος","Silver","$");
            var cfg=Path.Combine(dir,"config.json");
            new AppConfig{BarsEnabled=false,CheckForUpdates=false,HistoryFromYahoo=false,Watchlist=new(){gold,silver},
                EconomicEvents=new(){new("inside","Synthetic calendar event","US",new DateTimeOffset(2026,3,6,12,0,0,TimeSpan.Zero),"Fixture"),
                    new("outside","Outside","US",new DateTimeOffset(2026,4,1,12,0,0,TimeSpan.Zero),"Fixture")}}.Save(cfg);
            using var host=new TickerHost(cfg);
            foreach(var instrument in new[]{gold,silver})
            {
                var key=QuoteHistoryKeys.ResolveLegacySpot(instrument.StoreKey);
                foreach(var (day,price) in new[]{("20260302",100m),("20260305",120m),("20260309",instrument==gold?90m:108m),("20260312",125m)})
                    host.QuoteService.Store.RecordCandle(key,day,price,price,price,price);
            }
            int appendDay=13;
            foreach(var language in new[]{"el","en","ar"})
            {
                Loc.SetLanguage(language);
                using var form=new AnalyticsForm(host){ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
                    Location=new System.Drawing.Point(-4000,0),Size=new System.Drawing.Size(1100,760)};
                var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                T Field<T>(string name)=>(T)typeof(AnalyticsForm).GetField(name,flags)!.GetValue(form)!;
                form.Show();Application.DoEvents();form.ShowView(7);Application.DoEvents();
                var chart=Field<DrawdownChart>("riskChart");var lines=Field<ListView>("lines");
                Assert.True(chart.Visible);Assert.Equal(4,chart.Points.Count);
                Assert.Equal(25d,chart.Points.Max(p=>p.LossPercent));
                Assert.Equal("inside",Assert.Single(chart.Events).Id);
                Assert.Equal(new DateOnly(2026,3,9),chart.Points[2].Day);
                lines.SelectedIndices.Clear();lines.Items[1].Selected=true;Application.DoEvents();
                Assert.Equal(10d,chart.Points.Max(p=>p.LossPercent),8);
                chart.SelectPoint(1);
                var selectedKey=chart.InstrumentKey;
                form.Reload();Application.DoEvents();
                Assert.Equal(10d,chart.Points.Max(p=>p.LossPercent),8);
                Assert.Equal(selectedKey,chart.InstrumentKey);
                Assert.Equal(new DateOnly(2026,3,5),chart.Points[chart.SelectedObservation].Day);
                // Append a real stored fixture observation: historical focus stays on its original date.
                var priorCount=chart.Points.Count;
                host.QuoteService.Store.RecordCandle(QuoteHistoryKeys.ResolveLegacySpot(silver.StoreKey),$"202603{appendDay++:00}",126m,126m,126m,126m);
                form.Reload();Application.DoEvents();
                Assert.Equal(priorCount+1,chart.Points.Count);
                Assert.Equal(new DateOnly(2026,3,5),chart.Points[chart.SelectedObservation].Day);
                lines.SelectedIndices.Clear();lines.Items[0].Selected=true;Application.DoEvents();
                Assert.NotEqual(selectedKey,chart.InstrumentKey);
                Assert.Equal(chart.Points.Count-1,chart.SelectedObservation);
                foreach(var mode in new[]{"light","dark"})
                {
                    Theme.SetMode(mode,.94);Application.DoEvents();
                    Assert.True(chart.Width>200&&chart.Height>100);
                    using var bitmap=new System.Drawing.Bitmap(form.ClientSize.Width,form.ClientSize.Height);
                    form.DrawToBitmap(bitmap,form.ClientRectangle);
                    if(Environment.GetEnvironmentVariable("OPSIS_RISK_RENDER_DIR") is {Length:>0} output)
                    {
                        Directory.CreateDirectory(output);
                        bitmap.Save(Path.Combine(output,$"risk-drawdown-{language}-{mode}.png"),System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                form.ShowView(0);Application.DoEvents();Assert.False(chart.Visible);Assert.Empty(chart.Points);
                form.Close();
            }
        }
        finally{Loc.SetLanguage(original);Theme.SetMode("system",.94);try{Directory.Delete(dir,true);}catch(IOException){}}
    });

    [Fact]
    public void GeographyLegendSelectionUsesSameCellsInBothDirections()
    {
        var map=new System.Drawing.Rectangle(8,8,300,120);
        var left=new System.Drawing.Point(9,137);
        var right=new System.Drawing.Point(159,137);
        Assert.Equal(0,AnalyticsForm.GeographyLegendIndexAt(map,2,20,3,false,left));
        Assert.Equal(1,AnalyticsForm.GeographyLegendIndexAt(map,2,20,3,false,right));
        Assert.Equal(1,AnalyticsForm.GeographyLegendIndexAt(map,2,20,3,true,left));
        Assert.Equal(0,AnalyticsForm.GeographyLegendIndexAt(map,2,20,3,true,right));
        Assert.Equal(-1,AnalyticsForm.GeographyLegendIndexAt(map,2,20,3,false,new System.Drawing.Point(159,157)));
        Assert.Equal(-1,AnalyticsForm.GeographyLegendIndexAt(map,2,20,3,true,new System.Drawing.Point(9,157)));
        Assert.Equal(-1,AnalyticsForm.GeographyLegendIndexAt(map,2,20,3,false,new System.Drawing.Point(9,127)));
    }

    [Fact]
    public void IndicatorHitTestUsesObservedMonthsAcrossGaps()
    {
        var rows=new[]{
            new EconomicObservation(EconomicCalendar.BlsCpiSeries,new DateOnly(2026,1,1),100,"index",""),
            new EconomicObservation(EconomicCalendar.BlsCpiSeries,new DateOnly(2026,4,1),102,"index",""),
            new EconomicObservation(EconomicCalendar.BlsCpiSeries,new DateOnly(2026,5,1),103,"index","")};
        var plot=new System.Drawing.Rectangle(50,20,400,80);
        Assert.Equal(0,AnalyticsForm.IndicatorIndexAt(plot,new System.Drawing.Point(50,50),rows));
        Assert.Equal(1,AnalyticsForm.IndicatorIndexAt(plot,new System.Drawing.Point(250,50),rows));
        Assert.Equal(2,AnalyticsForm.IndicatorIndexAt(plot,new System.Drawing.Point(450,50),rows));
        Assert.Equal(-1,AnalyticsForm.IndicatorIndexAt(plot,new System.Drawing.Point(451,50),rows));
        Assert.Equal(-1,AnalyticsForm.IndicatorIndexAt(plot,new System.Drawing.Point(100,50),Array.Empty<EconomicObservation>()));
    }

    [Fact]
    public void RelationGraphAlwaysKeepsBothSelectedNamesWithinCapacity()
    {
        var links=new[]{new EntityLink("High A","High B",100,Array.Empty<string>()),
            new EntityLink("Rare A","Rare B",1,Array.Empty<string>()),
            new EntityLink("High A","High C",80,Array.Empty<string>())};
        Assert.Equal(new[]{"Rare A","Rare B"},AnalyticsForm.RelationNames(links,2,1));
        Assert.Equal(4,AnalyticsForm.RelationNames(links,4,1).Distinct().Count());
        Assert.Contains("High A",AnalyticsForm.RelationNames(links,2,-1));
        Assert.Empty(AnalyticsForm.RelationNames(links,0,1));
    }

    [Fact]
    public void RelationGraphPointerUsesSharedGeometryAndDoesNotGuessAmbiguousConnections()
    {
        var rows=new[]{
            new EntityLink("A","B",5,Array.Empty<string>()),
            new EntityLink("A","C",4,Array.Empty<string>())};
        var area=new System.Drawing.Rectangle(10,20,400,240);
        foreach(bool rtl in new[]{false,true})
        {
            var nodes=AnalyticsForm.RelationLayout(rows,area,40,100,0,rtl);
            Assert.Equal(3,nodes.Count);
            Assert.Equal(rtl,nodes["A"].Label.Left>nodes["B"].Label.Left);
            var unique=nodes["B"].Label.Location;
            unique.Offset(5,5);
            Assert.Equal(0,AnalyticsForm.RelationIndexAt(rows,nodes,area,unique,-1,6));
            var shared=nodes["A"].Label.Location;
            shared.Offset(5,5);
            Assert.Equal(-1,AnalyticsForm.RelationIndexAt(rows,nodes,area,shared,-1,6));
            Assert.Equal(1,AnalyticsForm.RelationIndexAt(rows,nodes,area,shared,1,6));
            Assert.Equal(-1,AnalyticsForm.RelationIndexAt(rows,nodes,area,new System.Drawing.Point(0,0),0,6));
        }
        var simple=new[]{rows[0]};
        var pair=AnalyticsForm.RelationLayout(simple,area,40,100,-1,false);
        Assert.Equal(0,AnalyticsForm.RelationIndexAt(simple,pair,area,
            new System.Drawing.Point(area.Left+area.Width/2,area.Top+area.Height/2),-1,6));
        Assert.Empty(AnalyticsForm.RelationLayout(rows,new System.Drawing.Rectangle(0,0,20,20),40,5,0,false));
    }

    [Fact]
    public void EntityAndRelationReloadRestoresIdentityNotPreviousRowNumber()
    {
        var original=new EntityLink("European Commission","Angela Merkel",2,Array.Empty<string>());
        var changed=new[]{new EntityLink("Other A","Other B",10,Array.Empty<string>()),
            new EntityLink("angela merkel","European Commission",5,Array.Empty<string>())};
        Assert.Equal(1,AnalyticsForm.RelationEvidenceRow(changed,original));
        Assert.Equal(-1,AnalyticsForm.RelationEvidenceRow(changed,new EntityLink("Missing","Pair",1,Array.Empty<string>())));
        Assert.Equal(-1,AnalyticsForm.RelationEvidenceRow(changed,null));
        var entities=new[]{new NewsEntity("Other",10,2,Array.Empty<string>()),
            new NewsEntity("European Commission",4,3,Array.Empty<string>())};
        Assert.Equal(1,AnalyticsForm.EntityEvidenceRow(entities,"european commission"));
        Assert.Equal(-1,AnalyticsForm.EntityEvidenceRow(entities,"Missing"));
        Assert.Equal(-1,AnalyticsForm.EntityEvidenceRow(entities,null));
    }

    [Fact]
    public void VersionHistoryAdmitsOnlyExactArticleAndShowsSelectedRecordedTitles() => OnSta(() =>
    {
        var now=DateTimeOffset.UtcNow;
        var item=new NewsItem("Current","https://example.org/A","A",now);
        var cluster=new StoryCluster("id","Current",now,new[]{item},1);
        var first=new ArticleChange(item.Url,"Original","Intermediate",false,now.AddHours(-1));
        var last=new ArticleChange(item.Url+"#anchor","Intermediate","Current",true,now);
        var admitted=P3EvidenceForm.AdmittedChanges(item.Url,new[]{first,last,last,
            last with{Url="https://example.org/a"},last with{Url="http://127.0.0.1/x"}});
        Assert.Equal(new[]{last,first},admitted);
        using var form=new P3EvidenceForm(cluster);
        using var history=form.CreateVersionHistory(admitted);
        history.ShowInTaskbar=false;history.StartPosition=FormStartPosition.Manual;
        history.Location=new System.Drawing.Point(-4000,0);
        history.Show();Application.DoEvents();
        var list=Assert.IsType<ListView>(Assert.Single(history.Controls.Find("story-evidence-version-history",true)));
        var before=Assert.IsType<TextBox>(Assert.Single(history.Controls.Find("story-version-before",true)));
        var after=Assert.IsType<TextBox>(Assert.Single(history.Controls.Find("story-version-after",true)));
        Assert.Equal(2,list.Items.Count);
        Assert.Contains("Intermediate",before.Text);Assert.Contains("Current",after.Text);
        list.SelectedIndices.Clear();list.Items[1].Selected=true;Application.DoEvents();
        Assert.Contains("Original",before.Text);Assert.Equal("Intermediate",after.Text);
        history.Close();
    });

    [Fact]
    public void EvidenceMenuRejectsUnsafeLinksAndPreservesDistinctReportAddresses()
    {
        var links=new string?[]{"https://example.org/A","https://EXAMPLE.org/A#copy",
            "https://example.org/a","https://example.org/A?q=1","http://127.0.0.1/private",
            "https://user@example.org/","javascript:alert(1)",null};
        Assert.Equal(new[]{"https://example.org/A","https://example.org/a","https://example.org/A?q=1"},
            AnalyticsForm.AdmittedEvidenceLinks(links));
        Assert.Equal(10,AnalyticsForm.AdmittedEvidenceLinks(Enumerable.Range(0,20)
            .Select(i=>"https://example.org/"+i)).Count);
    }

    [Fact]
    public void ComparisonPlotUsesObservedDateSpacingAndMirrorsPointerSelection()
    {
        var first=new DateOnly(2026,1,1);
        var dates=new[]{first,first.AddDays(1),first.AddDays(10)};
        var plot=new System.Drawing.Rectangle(50,20,100,80);
        Assert.Equal(60f,LineChart.ComparisonX(dates,1,plot,false));
        Assert.Equal(140f,LineChart.ComparisonX(dates,1,plot,true));
        Assert.Equal(1,LineChart.ComparisonIndexAt(dates,plot,new System.Drawing.Point(60,50),false));
        Assert.Equal(1,LineChart.ComparisonIndexAt(dates,plot,new System.Drawing.Point(140,50),true));
        Assert.Equal(2,LineChart.ComparisonIndexAt(dates,plot,new System.Drawing.Point(150,50),false));
        Assert.Equal(-1,LineChart.ComparisonIndexAt(dates,plot,new System.Drawing.Point(151,50),false));
    }

    [Fact]
    public void ComparisonChartKeepsExactObservedSelectionAndClearsMissingDate() => OnSta(() =>
    {
        using var chart=new LineChart();
        var first=new DateOnly(2026,1,1);
        IndexedPriceComparison Data(params DateOnly[] dates)=>new(dates,new[]{
            new IndexedPriceLine("a","A",dates.Select((_,i)=>100d+i).ToArray()),
            new IndexedPriceLine("b","B",dates.Select((_,i)=>100d+2*i).ToArray())});
        chart.SetComparison(Data(first,first.AddDays(1),first.AddDays(10)));
        Assert.Equal(first.AddDays(10),chart.SelectedComparisonDay);
        chart.SelectComparisonDay(first.AddDays(1));
        Assert.Contains("2026-01-02",chart.AccessibleDescription);
        Assert.Contains("A:",chart.AccessibleDescription);
        chart.SetComparison(Data(first,first.AddDays(1),first.AddDays(12)));
        Assert.Equal(first.AddDays(1),chart.SelectedComparisonDay);
        chart.SetComparison(Data(first,first.AddDays(12)));
        Assert.Null(chart.SelectedComparisonDay);
        chart.SelectComparisonDay(first.AddDays(2));
        Assert.Null(chart.SelectedComparisonDay);
        chart.SetData(new[]{100d,101d},new[]{100d,102d});
        Assert.False(chart.TabStop);
    });

    [Fact]
    public void NearMoveRefreshRestoresExactInstrumentAndEvidenceOnly()
    {
        string[] keys={"silver","gold"};
        int[] headers={0,2};
        string?[] links={null,"https://example.org/A",null,"https://example.org/a","https://example.org/A"};
        Assert.Equal(4,AnalyticsForm.RestoreNearMoveRow(keys,headers,links,"gold","https://EXAMPLE.org/A#copy"));
        Assert.Equal(3,AnalyticsForm.RestoreNearMoveRow(keys,headers,links,"gold","https://example.org/a"));
        Assert.Equal(2,AnalyticsForm.RestoreNearMoveRow(keys,headers,links,"gold",null));
        Assert.Equal(-1,AnalyticsForm.RestoreNearMoveRow(keys,headers,links,"gold","https://example.org/missing"));
        Assert.Equal(-1,AnalyticsForm.RestoreNearMoveRow(keys,headers,links,"missing",null));
    }

    [Fact]
    public void TrendMirrorsDrawingAndPointerAdmissionTogether()
    {
        var plot=new System.Drawing.Rectangle(50,20,100,80);
        Assert.Equal(125f,AnalyticsForm.TrendBucketLeft(plot,0,4,true));
        Assert.Equal(50f,AnalyticsForm.TrendBucketLeft(plot,3,4,true));
        Assert.Equal(0,AnalyticsForm.TrendIndexAt(plot,new System.Drawing.Point(149,50),4,true));
        Assert.Equal(1,AnalyticsForm.TrendIndexAt(plot,new System.Drawing.Point(124,50),4,true));
        Assert.Equal(3,AnalyticsForm.TrendIndexAt(plot,new System.Drawing.Point(50,50),4,true));
        Assert.Equal(-1,AnalyticsForm.TrendIndexAt(plot,new System.Drawing.Point(150,50),4,true));
    }

    [Fact]
    public void NearMoveTilesMapEvidenceRowsWithoutAssumingOneRowPerTile()
    {
        int[] headers={0,4,7};
        Assert.Equal(0,AnalyticsForm.NearMoveTileForRow(headers,3,9));
        Assert.Equal(1,AnalyticsForm.NearMoveTileForRow(headers,4,9));
        Assert.Equal(2,AnalyticsForm.NearMoveTileForRow(headers,8,9));
        Assert.Equal(-1,AnalyticsForm.NearMoveTileForRow(headers,9,9));
        Assert.Equal(-1,AnalyticsForm.NearMoveTileForRow(headers,-1,9));
        Assert.Equal(-1,AnalyticsForm.NearMoveTileForRow(Array.Empty<int>(),0,1));
    }

    [Fact]
    public void StoryTimelineUsesRealTimeSpacingAndCyclesCoincidentReports()
    {
        var first=new DateTimeOffset(2026,12,1,0,0,0,TimeSpan.Zero);
        var rows=new[]{
            new StoryTimelineEntry(first,"A","A","https://example.org/a"),
            new StoryTimelineEntry(first.AddHours(1),"B","B","https://example.org/b"),
            new StoryTimelineEntry(first.AddHours(1),"C","C","https://example.org/c"),
            new StoryTimelineEntry(first.AddHours(10),"D","D","https://example.org/d")};
        var plot=new System.Drawing.Rectangle(10,10,100,30);
        Assert.Equal(20f,P2InsightsForm.StoryTimelineX(first,rows[^1].At,rows[1].At,plot,false));
        Assert.Equal(100f,P2InsightsForm.StoryTimelineX(first,rows[^1].At,rows[1].At,plot,true));
        Assert.Equal(1,P2InsightsForm.StoryTimelineIndexAt(rows,plot,new System.Drawing.Point(20,20),false));
        Assert.Equal(2,P2InsightsForm.StoryTimelineIndexAt(rows,plot,new System.Drawing.Point(20,20),false,1));
        Assert.Equal(-1,P2InsightsForm.StoryTimelineIndexAt(rows,plot,new System.Drawing.Point(20,50),false));
    }

    [Fact]
    public void TrendHitTestUsesExactBucketAndRejectsOutsidePlot()
    {
        var plot=new System.Drawing.Rectangle(50,20,101,80);
        Assert.Equal(0,AnalyticsForm.TrendIndexAt(plot,new System.Drawing.Point(50,20),4));
        Assert.Equal(1,AnalyticsForm.TrendIndexAt(plot,new System.Drawing.Point(76,50),4));
        Assert.Equal(3,AnalyticsForm.TrendIndexAt(plot,new System.Drawing.Point(150,99),4));
        Assert.Equal(-1,AnalyticsForm.TrendIndexAt(plot,new System.Drawing.Point(151,50),4));
        Assert.Equal(-1,AnalyticsForm.TrendIndexAt(plot,new System.Drawing.Point(80,100),4));
        Assert.Equal(-1,AnalyticsForm.TrendIndexAt(plot,new System.Drawing.Point(80,50),0));
        Assert.Equal(-1,AnalyticsForm.TrendIndexAt(new System.Drawing.Rectangle(0,0,20,20),new System.Drawing.Point(5,5),4));
    }

    [Fact]
    public void RiskChartFiltersCalendarAndExposesSelectedDateEvidence() => OnSta(() =>
    {
        using var chart=new DrawdownChart();
        var first=new DateOnly(2026,3,2);
        var last=first.AddDays(4);
        var points=new[]{new DrawdownObservation(first,100m,first,0),
            new DrawdownObservation(last,90m,first,10)};
        EconomicEvent Entry(string title,DateOnly day)=>new(title,title,"US",
            new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue),TimeSpan.Zero),"Fixture");
        var events=new[]{Entry("Outside before",first.AddDays(-1)),Entry("First date",first),
            Entry("Between observations",first.AddDays(2)),Entry("Last date",last),
            Entry("Outside after",last.AddDays(1))};
        chart.SetData("fixture","Fixture",points,events);
        Assert.Equal(3,chart.Events.Count);
        Assert.Contains("Last date",chart.AccessibleDescription);
        Assert.DoesNotContain("Outside",chart.AccessibleDescription);
        chart.SelectPoint(0);
        Assert.Contains("First date",chart.SelectedCalendarContext);
        Assert.DoesNotContain("Last date",chart.AccessibleDescription);
        Assert.DoesNotContain("Between observations",chart.SelectedCalendarContext);
        chart.SetData("fixture","Fixture",Array.Empty<DrawdownObservation>(),events);
        Assert.Empty(chart.Events);Assert.Empty(chart.SelectedCalendarContext);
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
            var evidence=(ListView)Field("lines");
            Assert.Equal(2,evidence.Items.Count);
            evidence.Items[1].Selected=true;
            form.Reload();Application.DoEvents();
            Assert.Equal(1,Assert.Single(evidence.SelectedIndices.Cast<int>()));
            typeof(AnalyticsForm).GetField("observations",flags)!.SetValue(form,rows.Append(
                rows[0] with { Month=new DateOnly(2026,2,1) }).ToArray());
            form.Reload();Application.DoEvents();
            Assert.Equal(2,Assert.Single(evidence.SelectedIndices.Cast<int>()));
            var selector=Field("indicatorSeries");
            selector.GetType().GetProperty("SelectedIndex")!.SetValue(selector,2);
            Application.DoEvents();
            Assert.Equal(EconomicCalendar.EurostatInflationSeries,Assert.Single((IReadOnlyList<EconomicObservation>)Field("indicatorChart")).SeriesId);
            Assert.Single(((ListView)Field("lines")).Items.Cast<ListViewItem>());
            Assert.Empty(evidence.SelectedIndices.Cast<int>());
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
    public void CorporateProviderBudgetIsAtomicAndRefusalPersists()
    {
        var now=new DateTimeOffset(2026,12,2,12,0,0,TimeSpan.Zero);
        var budget=new P2InsightsForm.CorporateRequestBudget(TimeSpan.FromMinutes(1));
        var independent=new P2InsightsForm.CorporateRequestBudget(TimeSpan.FromMinutes(1));
        var accepted=0;
        Parallel.For(0,32,_=>{if(budget.TryReserve(now))Interlocked.Increment(ref accepted);});
        Assert.Equal(1,accepted);
        Assert.False(budget.CanReserve(now.AddSeconds(59)));
        Assert.True(budget.TryReserve(now.AddMinutes(1)));
        budget.Refuse();
        Assert.True(budget.IsRefused);
        Assert.False(budget.CanReserve(now.AddDays(365)));
        Assert.False(budget.TryReserve(now.AddDays(365)));
        Assert.True(independent.TryReserve(now));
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
            form.Close(); Application.DoEvents();
            Assert.Null(Field("calendarTimer"));
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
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

    [Fact]
    public void EvidenceVersionsControlOnlyEnablesForSelectedObservedReport() => OnSta(() =>
    {
        var now=DateTimeOffset.UtcNow;
        var a=new NewsItem("First report","https://example.org/Case","A",now);
        var b=new NewsItem("Second report","https://example.org/case","B",now.AddMinutes(-1));
        var cluster=new StoryCluster(a.Url,a.Title,now,new[]{a,b},2);
        var change=new ArticleChange(a.Url,"Prior headline",a.Title,false,now);
        using var form=new P3EvidenceForm(cluster,null,url=>url==a.Url?new[]{change}:Array.Empty<ArticleChange>())
            {ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new System.Drawing.Point(-4000,0)};
        form.Show(); Application.DoEvents();
        var list=Assert.IsType<ListView>(Assert.Single(form.Controls.Find("story-evidence-reports",true)));
        var button=Assert.Single(form.Controls.Find("story-evidence-versions",true));
        Assert.False(button.Enabled);
        list.Items[0].Selected=true; Application.DoEvents();
        Assert.True(button.Enabled);
        list.Items[1].Selected=true; Application.DoEvents();
        Assert.False(button.Enabled);
        list.Items[0].Selected=false; Application.DoEvents();
        Assert.False(button.Enabled);
        form.Close();
    });
}
