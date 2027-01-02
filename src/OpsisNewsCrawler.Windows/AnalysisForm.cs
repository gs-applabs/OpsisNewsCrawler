using System.Globalization;
using System.Text;
using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// The market-analysis window: candlestick chart, a simple back-test, a fear &amp; greed gauge of the watched instruments and an optional
/// assistant (the user's own Anthropic key). Ideas from stonks-cli (MIT: charts, portfolio, AI chat) and greek-stocks-ai (indicators, fear &amp; greed),
/// written from scratch; every number comes from the prices this program has stored. Not investment advice.
/// </summary>
internal sealed class AnalysisForm : Form
{
    private sealed record Item(string Code, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly TickerHost host;
    private readonly FlatNav nav = new() { Dock = DockStyle.Fill };
    private List<Item> items = new();
    private bool syncing;

    // chart page
    private FlatComboBox chartInstrument = null!, chartRange = null!;
    private CandleChart chart = null!;
    private FlatList compareInstruments=null!;
    private FlatComboBox compareRange=null!,compareMode=null!;
    private FlatButton importCorporate=null!,removeCorporate=null!;
    private Label compareNote=null!;
    private readonly HashSet<string> selectedCorporate=new(StringComparer.OrdinalIgnoreCase);
    private List<Item> comparisonItems=new();
    private bool corporateInitialized;
    private LineChart compareChart=null!;
    private ListView compareTable=null!;
    private FlatCheckBox compareFigures=null!;
    private IndexedPriceComparison? comparisonSnapshot;
    private bool rebuildingComparisonTable;
    private Label compareSummary=null!;
    private readonly HashSet<string> selectedComparison=new(StringComparer.OrdinalIgnoreCase);
    private bool comparisonInitialized;
    private Label chartInfo = null!;
    private FlatCheckBox chartBands = null!;
    private FlatCheckBox chartMacd = null!;

    // back-test page
    private FlatComboBox btInstrument = null!, btStrategy = null!;
    private FlatNumber btFast = null!, btSlow = null!, btBuy = null!, btSell = null!;
    private Label btSummary = null!, btNote = null!;
    private LineChart btChart = null!;
    private DataGridView btTrades = null!;

    // fear & greed page
    private FearGreedGauge gauge = null!;
    private FlowLayoutPanel fgRows = null!;
    private Label fgNote = null!;

    // assistant page
    private TextBox transcript = null!;
    private FlatText question = null!, keyBox = null!;
    private FlatButton sendButton = null!, saveKey = null!, removeKey = null!;
    private FlatCheckBox shareData = null!;
    private FlatComboBox modelBox = null!;
    private FlatText gatewayPortBox = null!;
    private Label gatewayNotice = null!, gatewayStatus = null!, aiPrivacy = null!, aiIntro = null!;
    private FlatButton gatewayProbe = null!;
    private readonly UiRequestSlot probeRequest = new();
    private bool aiSettingsSync, aiSettingsWriteFailed;
    private Control gatewayBar = null!, credentialRow = null!;
    private static readonly string[] AssistantRoutes = AiAssistant.Models.Concat(new[] { KombosAssistant.Auto, KombosAssistant.Local }).ToArray();
    private string ActiveProtectedKey => KombosAssistant.IsRoute(host.Config.AiModel) ? host.Config.KombosTokenProtected : host.Config.AiKeyProtected;
    private Panel keyPanel = null!, askPanel = null!;
    private readonly List<AiMessage> conversation = new();
    private readonly UiRequestSlot askRequest = new();
    private bool conversationContainsSharedData;
    private bool analysisReleased;
    private int quoteUpdatePosted;

    public AnalysisForm(TickerHost host)
    {
        this.host = host;
        Text = Loc.T("app.name") + " — " + Loc.T("analysis.title");
        Icon = AppIcon.Get();
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1180, 720);
        MinimumSize = new Size(900, 560);
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        RightToLeft = Loc.IsRtl ? RightToLeft.Yes : RightToLeft.No;

        nav.AddGroup(Loc.T("analysis.group"));
        nav.AddPage(Loc.T("analysis.tab.chart"), BuildChartPage());
        nav.AddPage(Loc.T("analysis.tab.backtest"), BuildBacktestPage());
        nav.AddPage(Loc.T("analysis.tab.fear"), BuildFearPage());
        nav.AddPage(Loc.T("analysis.tab.mood"), BuildMoodPage());
        nav.AddPage(Loc.T("analysis.tab.ai"), BuildAiPage());
        nav.AddPage(Loc.T("analysis.compare.title"),BuildComparisonPage());
        Controls.Add(nav);
        nav.SelectedIndexChanged+=(_,_)=>AcceptButton=nav.SelectedIndex==4?sendButton:null;

        LoadItems();
        nav.SelectedIndexChanged += (_, _) => { if (nav.SelectedIndex != 4) { LoadItems(); Refill(); } };
        host.QuotesUpdated += OnQuotes;
        FormClosed += (_, _) => ReleaseAnalysis();
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape && !question.ContainsFocus) Close(); };
        HandleCreated += (_, _) => Theme.ApplyTitleBar(this);
        Theme.Apply(this);
        host.RefreshPortfolio();   // make sure the prices are being fetched
        host.StartHistoryBackfill(); // only does something when the user switched Yahoo history on
        Refill();
    }

    /// <summary>Test aid: the page shown first (0 chart, 1 back-test, 2 fear &amp; greed, 3 assistant).</summary>
    public void ShowPage(int index) => nav.SelectedIndex = index;

    private void ReleaseAnalysis()
    {
        if (analysisReleased) return;
        analysisReleased = true;
        host.QuotesUpdated -= OnQuotes;
        probeRequest.Cancel();
        askRequest.Cancel();
        conversation.Clear();
        conversationContainsSharedData = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ReleaseAnalysis();
        base.Dispose(disposing);
    }

    private void OnQuotes()
    {
        if (analysisReleased || IsDisposed || Disposing || !IsHandleCreated ||
            Interlocked.Exchange(ref quoteUpdatePosted, 1) != 0) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                Interlocked.Exchange(ref quoteUpdatePosted, 0);
                if (analysisReleased || IsDisposed || Disposing || !Visible) return;
                // The AI page has no live chart; refresh its input only when the user asks.
                if (nav.SelectedIndex != 4) { LoadItems(); Refill(); }
            }));
        }
        catch (InvalidOperationException) when (analysisReleased || IsDisposed || Disposing || !IsHandleCreated)
        { Interlocked.Exchange(ref quoteUpdatePosted, 0); }
    }

    // ---- instruments ---------------------------------------------------------------------------------------------

    private void LoadItems()
    {
        var greek = Loc.IsGreek;
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (inst, _) in host.QuoteService.LastQuotes) map[inst.StoreKey] = $"{inst.Symbol} — {(greek ? inst.NameEl : inst.NameEn)}";
        foreach (var w in host.Config.Watchlist) map[w.StoreKey] = $"{w.Symbol} — {(greek ? w.NameEl : w.NameEn)}";
        foreach (var p in host.Config.Portfolio) map[p.StoreKey] = $"{p.Symbol} — {p.DisplayName(greek)}";
        var ambiguous=host.Config.Watchlist.Where(w=>QuoteHistoryKeys.IsSpot(w.Source)).Select(w=>w.Code)
            .Concat(host.Config.Portfolio.Where(p=>QuoteHistoryKeys.IsSpot(p.Source)).Select(p=>p.Code))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var code in host.QuoteService.Store.Codes())
            if(!QuoteHistoryKeys.IsLegacyAmbiguous(code)&&!ambiguous.Contains(code))map.TryAdd(code,code);
        var store = host.QuoteService.Store;
        var next = map.Select(kv => (Item: new Item(kv.Key, kv.Value), Count: store.CandleCount(kv.Key)))
            .Where(i => i.Count > 0).OrderByDescending(i => i.Count)
            .ThenBy(i => i.Item.Label, StringComparer.CurrentCultureIgnoreCase).Select(i => i.Item).ToList();
        if (items.SequenceEqual(next)) return;
        var previous = items;
        items = next;
        syncing = true;
        try
        {
            foreach (var combo in new[] { chartInstrument, btInstrument })
            {
                var keep = combo.SelectedIndex >= 0 && combo.SelectedIndex < previous.Count ? previous[combo.SelectedIndex] : null;
                var index = keep is null ? 0 : Math.Max(0, items.FindIndex(i => string.Equals(i.Code, keep.Code, StringComparison.OrdinalIgnoreCase)));
                combo.SetItems(items.Select(i => i.Label), items.Count == 0 ? -1 : index);
            }
            ReloadComparisonItems();
        }
        finally { syncing = false; }
    }

    private Item? Selected(FlatComboBox combo) => combo.SelectedIndex >= 0 && combo.SelectedIndex < items.Count ? items[combo.SelectedIndex] : null;

    private IReadOnlyList<Candle> CandlesOf(Item? item) => item is null ? Array.Empty<Candle>() : host.QuoteService.Store.Candles(item.Code);

    private void Refill()
    {
        if (IsDisposed || syncing) return;
        switch (nav.SelectedIndex)
        {
            case 0: FillChart(); break;
            case 1: FillBacktest(); break;
            case 2: FillFear(); break;
            case 3: FillMood(); break;
            case 5: FillComparison();break;
        }
    }

    private static Panel NewPage()
    {
        var page = new Panel { AutoScroll = false, Padding = new Padding(18, 8, 18, 12) };
        // wrapped notes and summaries follow the width of the window
        page.Resize += (_, _) =>
        {
            foreach (var label in page.Controls.OfType<Label>())
                label.MaximumSize = new Size(Math.Max(200, page.ClientSize.Width - 40), 0);
        };
        return page;
    }

    private Control Bar(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 4, 0, 4) };
        flow.Controls.AddRange(controls);
        return flow;
    }

    private static Label Muted(string text, int width = 900) =>
        new() { Text = text, AutoSize = true, MaximumSize = new Size(width, 0), Tag = "muted", UseMnemonic = false, Margin = new Padding(0, 4, 0, 4) };

    private static Control Labelled(string text, Control control)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 14, 0) };
        using var font = new Font("Segoe UI", 9.5f);
        flow.Controls.Add(new Label { Text = text, AutoSize = false, Width = TextRenderer.MeasureText(text, font).Width + 12, Height = 32, TextAlign = ContentAlignment.MiddleLeft });
        flow.Controls.Add(control);
        return flow;
    }

    // ---- 1. chart ------------------------------------------------------------------------------------------------

    private Control BuildChartPage()
    {
        var page = NewPage();
        chartInstrument = new FlatComboBox { Width = 420 };
        chartRange = new FlatComboBox { Width = 170 };
        chartRange.SetItems(new[] { Loc.T("analysis.range.30"), Loc.T("analysis.range.60"), Loc.T("analysis.range.130"), Loc.T("analysis.range.all") }, 1);
        chartInfo = Muted("");
        chartBands = new FlatCheckBox { Text = Loc.T("analysis.bollinger"), Margin = new Padding(8, 6, 0, 0) };
        chartBands.CheckedChanged += (_, _) => FillChart();
        chartMacd = new FlatCheckBox { Text = Loc.T("analysis.macd"), Margin = new Padding(8, 6, 0, 0) };
        chartMacd.CheckedChanged += (_, _) => FillChart();
        chart = new CandleChart { Dock = DockStyle.Fill };
        chartInstrument.SelectedIndexChanged += (_, _) => { if (!syncing) FillChart(); };
        chartRange.SelectedIndexChanged += (_, _) => FillChart();
        var legend = Muted(Loc.T("analysis.legend"));
        legend.Dock = DockStyle.Bottom;
        page.Controls.Add(chart);
        page.Controls.Add(legend);
        page.Controls.Add(chartInfo);
        page.Controls.Add(Bar(Labelled(Loc.T("analysis.instrument"), chartInstrument), Labelled(Loc.T("analysis.range"), chartRange), chartBands, chartMacd));
        chartInfo.Dock = DockStyle.Top;
        return page;
    }

    private void FillChart()
    {
        var candles = CandlesOf(Selected(chartInstrument));
        var shown = chartRange.SelectedIndex switch { 0 => 30, 1 => 60, 2 => 130, _ => 100000 };
        chart.ShowBands = chartBands.Checked;
        chart.ShowMacd = chartMacd.Checked;
        chart.SetData(candles, shown, Loc.T(host.Config.HistoryFromYahoo ? "analysis.empty" : "analysis.emptyNoYahoo"));
        var exact = candles.Count(c => c.Exact);
        chartInfo.Text = candles.Count == 0 ? "" : Loc.T("analysis.info", candles.Count, exact);
    }

    // ---- 2. back-test --------------------------------------------------------------------------------------------

    private Control BuildComparisonPage()
    {
        var page=NewPage();
        compareInstruments=new FlatList{Dock=DockStyle.Fill,AccessibleName=Loc.T("analysis.instrument")};
        compareInstruments.SetShowChecks(true);
        compareRange=new FlatComboBox{Width=170};
        compareRange.SetItems(new[]{Loc.T("analysis.range.30"),Loc.T("analysis.range.60"),
            Loc.T("analysis.range.130"),Loc.T("analysis.range.all")},2);
        compareRange.AccessibleName=Loc.T("analysis.range");
        compareMode=new FlatComboBox{Width=240,AccessibleName=Loc.T("analysis.compare.title")};
        compareMode.SetItems(new[]{Loc.T("analysis.compare.price"),Loc.T("analysis.compare.split"),
            Loc.T("analysis.compare.total")},0);
        importCorporate=new FlatButton{Text=Loc.T("analysis.compare.corporateImport"),Visible=false};
        removeCorporate=new FlatButton{Text=Loc.T("btn.delete"),Visible=false,Enabled=false};
        importCorporate.Click+=(_,_)=>ImportCorporateHistory();
        removeCorporate.Click+=(_,_)=>RemoveCorporateHistory();
        compareSummary=Muted(Loc.T("analysis.compare.select"));compareSummary.Dock=DockStyle.Top;
        compareChart=new LineChart{Dock=DockStyle.Fill,AccessibleName=Loc.T("analysis.compare.title")};
        compareTable=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,GridLines=true,
            HideSelection=false,MultiSelect=true,Visible=false,AccessibleName=Loc.T("analyticsR5.figures"),
            RightToLeftLayout=Loc.IsRtl,UseCompatibleStateImageBehavior=false,Name="comparison-observed-values"};
        compareFigures=new FlatCheckBox{Text=Loc.T("analyticsR5.figures"),AccessibleName=Loc.T("analyticsR5.figures"),
            Margin=new Padding(8,6,0,0)};
        compareFigures.CheckedChanged+=(_,_)=>ShowComparisonSurface();
        compareNote=Muted(Loc.T("analysis.compare.note"));compareNote.Dock=DockStyle.Bottom;
        var split=new SplitContainer{Size=new Size(600,400),Dock=DockStyle.Fill,Orientation=Orientation.Horizontal,
            SplitterWidth=6,SplitterDistance=120,Panel1MinSize=60,Panel2MinSize=90};
        split.Panel1.Controls.Add(compareInstruments);split.Panel2.Controls.Add(compareChart);
        split.Panel2.Controls.Add(compareTable);
        page.Controls.Add(split);page.Controls.Add(compareNote);page.Controls.Add(compareSummary);
        page.Controls.Add(Bar(compareMode,Labelled(Loc.T("analysis.range"),compareRange),compareFigures,importCorporate,removeCorporate));
        compareTable.ClientSizeChanged+=(_,_)=>FitComparisonColumns();
        compareTable.SelectedIndexChanged+=(_,_)=>
        {
            if(!rebuildingComparisonTable&&compareTable.Visible&&compareTable.SelectedItems.Count==1&&
                compareTable.SelectedItems[0].Tag is DateOnly day)compareChart.SelectComparisonDay(day);
        };
        compareRange.SelectedIndexChanged+=(_,_)=>FillComparison();
        compareMode.SelectedIndexChanged+=(_,_)=>{ReloadComparisonItems();FillComparison();};
        compareInstruments.SelectedIndexChanged+=(_,_)=>UpdateCorporateButtons();
        compareInstruments.ItemChecked+=(index,value)=>
        {
            if(syncing||index<0||index>=comparisonItems.Count)return;
            var selected=CorporateMode?selectedCorporate:selectedComparison;
            var key=comparisonItems[index].Code;
            if(value&&selected.Count>=5){compareInstruments.SetChecked(index,false);return;}
            if(value)selected.Add(key);else selected.Remove(key);
            FillComparison();
        };
        return page;
    }

    private bool CorporateMode=>compareMode is not null&&compareMode.SelectedIndex>0;

    private void ReloadComparisonItems()
    {
        if(compareInstruments is null||compareMode is null||IsDisposed)return;
        var selected=CorporateMode?selectedCorporate:selectedComparison;
        var keepKey=compareInstruments.SelectedIndex>=0&&compareInstruments.SelectedIndex<comparisonItems.Count
            ?comparisonItems[compareInstruments.SelectedIndex].Code:null;
        comparisonItems=CorporateMode
            ?host.Config.CorporateReturnHistories.Select(h=>new Item(h.InstrumentKey,
                h.Label+" · "+h.Currency+" · "+h.Source)).ToList():items.ToList();
        selected.IntersectWith(comparisonItems.Select(i=>i.Code));
        if(CorporateMode?!corporateInitialized:!comparisonInitialized)
        {
            if(comparisonItems.Count>0)
            {
                foreach(var i in comparisonItems.Take(2))selected.Add(i.Code);
                if(CorporateMode)corporateInitialized=true;else comparisonInitialized=true;
            }
        }
        var keep=keepKey is null?-1:comparisonItems.FindIndex(i=>
            string.Equals(i.Code,keepKey,StringComparison.OrdinalIgnoreCase));
        compareInstruments.BeginUpdate();
        try
        {
            compareInstruments.ClearRows();
            foreach(var item in comparisonItems)compareInstruments.AddRow(item.Label,selected.Contains(item.Code));
            if(keep>=0&&keep<comparisonItems.Count)compareInstruments.SelectedIndex=keep;
        }
        finally{compareInstruments.EndUpdate();}
        compareNote.Text=Loc.T(CorporateMode?"analysis.compare.corporateNote":"analysis.compare.note");
        UpdateCorporateButtons();
    }

    private void UpdateCorporateButtons()
    {
        if(importCorporate is null||removeCorporate is null)return;
        importCorporate.Visible=removeCorporate.Visible=CorporateMode;
        removeCorporate.Enabled=CorporateMode&&compareInstruments.SelectedIndex>=0&&
            compareInstruments.SelectedIndex<comparisonItems.Count;
    }

    private void FillComparison()
    {
        if(syncing||compareChart is null||IsDisposed)return;
        int? range=compareRange.SelectedIndex switch{0=>30,1=>60,2=>130,_=>null};
        var selected=CorporateMode?selectedCorporate:selectedComparison;
        var inputs=new List<(string Key,string Label,IReadOnlyList<DatedClose> Prices)>();
        foreach(var item in comparisonItems.Where(i=>selected.Contains(i.Code)))
        {
            if(!CorporateMode)
            {
                inputs.Add((item.Code,item.Label,MarketMetrics.Series(CandlesOf(item),rejectConflictingDays:true)));
                continue;
            }
            var h=host.Config.CorporateReturnHistories.FirstOrDefault(x=>
                string.Equals(x.InstrumentKey,item.Code,StringComparison.OrdinalIgnoreCase));
            var series=h is null?null:CorporateReturnHistory.Indexed(h,compareMode.SelectedIndex==2);
            // Do not silently drop a selected series if its input is unusable.
            inputs.Add((item.Code,item.Label,series??Array.Empty<DatedClose>()));
        }
        var comparison=MarketMetrics.CompareAligned(inputs,range);
        comparisonSnapshot=comparison;
        compareChart.SetComparison(comparison);
        if(compareFigures.Checked)ReloadComparisonTable();
        compareSummary.Text=comparison is null?Loc.T(CorporateMode&&comparisonItems.Count==0?
            "analysis.compare.corporateEmpty":"analysis.compare.select"):
            Loc.T("analysis.compare.dates",comparison.Days.Count,comparison.Days[0].ToString("dd/MM/yyyy"),
                comparison.Days[^1].ToString("dd/MM/yyyy"));
    }

    private void ShowComparisonSurface()
    {
        if(compareChart is null||compareTable is null)return;
        compareChart.Visible=!compareFigures.Checked;
        compareTable.Visible=compareFigures.Checked;
        if(compareFigures.Checked){compareTable.BringToFront();ReloadComparisonTable(useChartDate:true);}
        else{compareChart.BringToFront();compareChart.Invalidate();}
    }

    private void FitComparisonColumns()
    {
        if(compareTable is null||compareTable.Columns.Count<2)return;
        int available=Math.Max(0,compareTable.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4);
        int dateWidth=Math.Max(125,Font.Height*7);
        compareTable.Columns[0].Width=dateWidth;
        int width=Math.Max(145,(available-dateWidth)/(compareTable.Columns.Count-1));
        for(int i=1;i<compareTable.Columns.Count;i++)compareTable.Columns[i].Width=width;
    }

    private void ReloadComparisonTable(bool useChartDate=false)
    {
        if(compareTable is null||compareTable.IsDisposed)return;
        var selected=useChartDate?new HashSet<string>(StringComparer.Ordinal):
            compareTable.SelectedItems.Cast<ListViewItem>().Select(i=>i.Text).ToHashSet(StringComparer.Ordinal);
        if(selected.Count==0&&compareChart.SelectedComparisonDay is {} day)
            selected.Add(day.ToString("yyyy-MM-dd"));
        var top=compareTable.TopItem?.Text;
        var hc=SystemInformation.HighContrast;
        compareTable.BackColor=hc?SystemColors.Window:Theme.Surface;
        compareTable.ForeColor=hc?SystemColors.WindowText:Theme.Text;
        rebuildingComparisonTable=true;
        compareTable.BeginUpdate();
        try
        {
            compareTable.Items.Clear();compareTable.Columns.Clear();
            compareTable.Columns.Add(Loc.T("hazard.detail.time"),140);
            if(comparisonSnapshot is not { } snapshot)
            {
                compareTable.Columns.Add(Loc.T("analyticsR5.figures"),220);
                compareTable.Items.Add(new ListViewItem(new[]{"—",Loc.T("analyticsR5.notEnough")}));
                return;
            }
            foreach(var line in snapshot.Lines)compareTable.Columns.Add(line.Label,160);
            for(int i=0;i<snapshot.Days.Count;i++)
            {
                var date=snapshot.Days[i].ToString("yyyy-MM-dd");
                var values=new[]{date}.Concat(snapshot.Lines.Select(line=>line.Values[i].ToString("0.00"))).ToArray();
                var row=new ListViewItem(values){Tag=snapshot.Days[i]};
                compareTable.Items.Add(row);
                row.Selected=selected.Contains(date);
                if(date==top||useChartDate&&row.Selected)row.EnsureVisible();
            }
        }
        finally{compareTable.EndUpdate();rebuildingComparisonTable=false;FitComparisonColumns();}
    }

    private void ImportCorporateHistory()
    {
        using var open=new OpenFileDialog{Filter="JSON (*.json)|*.json",Title=Loc.T("analysis.compare.corporateImport")};
        if(open.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            var history=CorporateReturnHistory.Read(open.FileName);
            // Display the actual source, currency and coverage before any local
            // replacement; the user attests the input, not a remote verification.
            var description=history.Label+" · "+history.Currency+" · "+history.Source+Environment.NewLine+
                history.CoverageStart.ToString("yyyy-MM-dd")+" – "+history.CoverageEnd.ToString("yyyy-MM-dd")+
                Environment.NewLine+(history.SourceUrl??"")+Environment.NewLine+Loc.T("analysis.compare.corporateConfirm");
            if(MessageBox.Show(this,description,Loc.T("analysis.compare.corporateImport"),MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning)!=DialogResult.OK)return;
            var previous=host.Config.CorporateReturnHistories;
            var next=previous.Where(h=>!string.Equals(h.InstrumentKey,history.InstrumentKey,StringComparison.OrdinalIgnoreCase)).ToList();
            if(next.Count>=CorporateReturnHistory.MaxHistories)throw new InvalidDataException("Corporate history capacity reached.");
            next.Add(history);
            SaveCorporateHistories(next);
            if(selectedCorporate.Count<5)selectedCorporate.Add(history.InstrumentKey);
            ReloadComparisonItems();FillComparison();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {MessageBox.Show(this,Loc.T("settings.importFailed")+Environment.NewLine+ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }

    private void RemoveCorporateHistory()
    {
        int i=compareInstruments.SelectedIndex;
        if(!CorporateMode||i<0||i>=comparisonItems.Count)return;
        var item=comparisonItems[i];
        if(MessageBox.Show(this,item.Label,Loc.T("btn.delete"),MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)!=DialogResult.OK)return;
        try
        {
            SaveCorporateHistories(host.Config.CorporateReturnHistories.Where(h=>
                !string.Equals(h.InstrumentKey,item.Code,StringComparison.OrdinalIgnoreCase)).ToList());
            selectedCorporate.Remove(item.Code);ReloadComparisonItems();FillComparison();
        }
        catch(IOException ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }

    private void SaveCorporateHistories(List<MarketCorporateHistory> next)
    {
        var previous=host.Config.CorporateReturnHistories;
        host.Config.CorporateReturnHistories=next;
        bool saved=false;
        try{saved=host.TrySaveConfig();}
        finally{if(!saved)host.Config.CorporateReturnHistories=previous;}
        if(!saved)throw new IOException(Loc.T("analyticsR5.savedFailed"));
    }

    private Control BuildBacktestPage()
    {
        var page = NewPage();
        btInstrument = new FlatComboBox { Width = 420 };
        btStrategy = new FlatComboBox { Width = 300 };
        btStrategy.SetItems(new[] { Loc.T("bt.sma"), Loc.T("bt.rsi"), Loc.T("bt.macd") }, 0);
        btFast = new FlatNumber(); btFast.Configure(2, 100, 1); btFast.SetValueSilently(20);
        btSlow = new FlatNumber(); btSlow.Configure(3, 250, 1); btSlow.SetValueSilently(50);
        btBuy = new FlatNumber(); btBuy.Configure(5, 50, 1); btBuy.SetValueSilently(30);
        btSell = new FlatNumber(); btSell.Configure(50, 95, 1); btSell.SetValueSilently(70);
        var run = new FlatButton { Text = Loc.T("bt.run") };
        run.SetPrimary(true);
        var fastLabel = Labelled(Loc.T("bt.fast"), btFast); var slowLabel = Labelled(Loc.T("bt.slow"), btSlow);
        var buyLabel = Labelled(Loc.T("bt.buyBelow"), btBuy); var sellLabel = Labelled(Loc.T("bt.sellAbove"), btSell);
        void Toggle() { var kind = btStrategy.SelectedIndex; fastLabel.Visible = slowLabel.Visible = kind == 0; buyLabel.Visible = sellLabel.Visible = kind == 1; }
        btStrategy.SelectedIndexChanged += (_, _) => { Toggle(); FillBacktest(); };
        Toggle();
        run.Click += (_, _) => FillBacktest();
        btInstrument.SelectedIndexChanged += (_, _) => { if (!syncing) FillBacktest(); };

        btSummary = new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(1000, 0), Font = new Font("Segoe UI Semibold", 10.5f), Margin = new Padding(0, 6, 0, 6) };
        btNote = Muted(Loc.T("bt.disclaimer"));
        btChart = new LineChart { Dock = DockStyle.Top, Height = 230, NameA = Loc.T("bt.strategy"), NameB = Loc.T("bt.buyhold") };
        btTrades = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false, BorderStyle = BorderStyle.None, EnableHeadersVisualStyles = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = Theme.Background, GridColor = Theme.Border, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            ColumnHeadersHeight = 32, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal
        };
        btTrades.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Surface, ForeColor = Theme.TextMuted, SelectionBackColor = Theme.Surface, SelectionForeColor = Theme.TextMuted, Font = new Font("Segoe UI Semibold", 9f) };
        btTrades.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Background, ForeColor = Theme.Text, SelectionBackColor = FlatDraw.SurfaceHover, SelectionForeColor = Theme.Text };
        foreach (var key in new[] { "bt.col.entry", "bt.col.exit", "bt.col.entryPrice", "bt.col.exitPrice", "bt.col.return" }) btTrades.Columns.Add(key, Loc.T(key));

        page.Controls.Add(btTrades);
        page.Controls.Add(btNote);
        page.Controls.Add(btChart);
        page.Controls.Add(btSummary);
        page.Controls.Add(Bar(Labelled(Loc.T("analysis.instrument"), btInstrument), Labelled(Loc.T("bt.strategy"), btStrategy), fastLabel, slowLabel, buyLabel, sellLabel, run));
        btSummary.Dock = DockStyle.Top; btNote.Dock = DockStyle.Bottom;
        return page;
    }

    private void FillBacktest()
    {
        var candles = CandlesOf(Selected(btInstrument));
        var closes = candles.Select(c => c.Close).ToList();
        btTrades.Rows.Clear();
        if (candles.Count == 0) { btSummary.Text = Loc.T("analysis.empty"); btChart.SetData(Array.Empty<double>(), Array.Empty<double>()); return; }
        var strategy = btStrategy.SelectedIndex switch { 0 => BacktestStrategy.SmaCross, 1 => BacktestStrategy.RsiReversion, _ => BacktestStrategy.MacdCross };
        var result = Backtest.Run(closes, strategy, btFast.Value, Math.Max(btSlow.Value, btFast.Value + 1), 14, btBuy.Value, btSell.Value);
        if (result.Problem is not null)
        {
            btSummary.Text = Loc.T("bt.notEnough", result.Problem, closes.Count);
            btChart.SetData(Array.Empty<double>(), Array.Empty<double>());
            return;
        }
        var bh = new List<double> { 100 };
        for (var i = 1; i < closes.Count; i++) bh.Add(closes[0] > 0 ? (double)(closes[i] / closes[0]) * 100 : 100);
        btChart.SetData(result.Equity, bh);
        btSummary.Text = Loc.T("bt.result", result.StrategyPercent.ToString("+0.0;-0.0;0.0"), result.BuyHoldPercent.ToString("+0.0;-0.0;0.0"), result.Trades.Count,
            result.Trades.Any(t => !t.Open) ? result.WinRatePercent.ToString("0") : "–", result.MaxDrawdownPercent.ToString("0.0"), result.DaysInMarket, result.Days);
        string Day(int i) => DateTime.TryParseExact(candles[i].Day, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("dd/MM/yyyy") : candles[i].Day;
        foreach (var t in result.Trades)
            btTrades.Rows.Add(Day(t.EntryIndex), t.ExitIndex is { } x ? Day(x) : Loc.T("bt.open"), t.EntryPrice.ToString("N2"), t.ExitPrice.ToString("N2"), t.ReturnPercent.ToString("+0.0;-0.0;0.0") + " %");
    }

    // ---- 3. fear & greed -----------------------------------------------------------------------------------------

    private Control BuildFearPage()
    {
        var page = NewPage();
        gauge = new FearGreedGauge { Dock = DockStyle.Top, Height = 300 };
        fgRows = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        fgNote = Muted("");
        fgNote.Dock = DockStyle.Bottom;
        page.Controls.Add(fgRows);
        page.Controls.Add(gauge);
        page.Controls.Add(fgNote);
        return page;
    }

    private void FillFear()
    {
        var store = host.QuoteService.Store;
        var series = items.Select(i => (IReadOnlyList<decimal>)store.Candles(i.Code).Select(c => c.Close).ToList()).ToList();
        var result = FearGreed.Compute(series);
        // Clear does not dispose WinForms children; release the old controls before rebuilding.
        foreach (Control old in fgRows.Controls.Cast<Control>().ToArray()) old.Dispose();
        if (result.Score is { } score && result.Level is { } level)
            gauge.SetValue(score, Loc.T("fg.level." + (int)level));
        else
            gauge.SetValue(null, Loc.T("fg.notEnough", result.Instruments, result.Missing));
        foreach (var comp in result.Components)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 3, 0, 3) };
            row.Controls.Add(new Label { Text = Loc.T("fg.comp." + comp.Id), AutoSize = false, Width = 260, Height = 28, TextAlign = ContentAlignment.MiddleLeft });
            row.Controls.Add(new ScoreBar { Value = comp.Score, Width = 300, Height = 18, Margin = new Padding(0, 5, 10, 0) });
            row.Controls.Add(new Label { Text = $"{comp.Score:0}  ·  {comp.Detail}", AutoSize = false, Width = 220, Height = 28, TextAlign = ContentAlignment.MiddleLeft, Tag = "muted" });
            fgRows.Controls.Add(row);
        }
        fgNote.Text = Loc.T("fg.note", result.Instruments);
        Theme.Apply(fgRows);
    }

    private sealed class ScoreBar : Control
    {
        public double Value { get; set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? Theme.Surface);
            using var back = FlatDraw.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), 6);
            using (var brush = new SolidBrush(Theme.Surface)) g.FillPath(brush, back);
            using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, back);
            var w = (int)((Width - 2) * Math.Clamp(Value, 0, 100) / 100);
            if (w < 4) return;
            var color = Value < 25 ? Color.FromArgb(214, 66, 66) : Value < 45 ? Color.FromArgb(232, 140, 60) : Value < 55 ? Color.FromArgb(220, 200, 70) : Value < 75 ? Color.FromArgb(140, 200, 80) : Color.FromArgb(46, 170, 98);
            using var fill = FlatDraw.Rounded(new Rectangle(1, 1, w, Height - 3), 5);
            using var fb = new SolidBrush(color);
            g.FillPath(fb, fill);
        }
    }

    // ---- 4. assistant --------------------------------------------------------------------------------------------

    private Control BuildAiPage()
    {
        var page = NewPage();
        var intro = aiIntro = Muted(Loc.T("ai.intro"));
        intro.Dock = DockStyle.Top;

        keyBox = new FlatText { Width = 520, Password = true };
        saveKey = new FlatButton { Text = Loc.T("ai.saveKey") };
        saveKey.SetPrimary(true);
        removeKey = new FlatButton { Text = Loc.T("ai.removeKey") };
        modelBox = new FlatComboBox { Width = 220 };
        modelBox.SetItems(AssistantRoutes, Math.Max(0, Array.IndexOf(AssistantRoutes, host.Config.AiModel)));
        gatewayPortBox = new FlatText { Width = 90, Value = host.Config.KombosGatewayPort.ToString() };
        gatewayNotice = Muted(Loc.T("ai.gatewayRouteNotice"));
        gatewayStatus = Muted("");
        gatewayProbe = new FlatButton { Text = Loc.T("ai.gatewayCheck") };
        gatewayProbe.Click += async (_, _) => await ProbeGatewayAsync();
        shareData = new FlatCheckBox { Text = Loc.T("ai.share"), Checked = host.Config.AiShareData };
        keyPanel = new Panel { Dock = DockStyle.Top, AutoSize = true };
        credentialRow = Labelled(Loc.T("ai.keyLabel"), keyBox);
        keyPanel.Controls.Add(Bar(credentialRow, saveKey, removeKey, Labelled(Loc.T("ai.model"), modelBox)));
        var gatewayPanel = new Panel { Dock = DockStyle.Top, AutoSize = true };
        gatewayPanel.Controls.Add(Bar(gatewayNotice));
        gatewayPanel.Controls.Add(Bar(Labelled(Loc.T("ai.gatewayPort"), gatewayPortBox), gatewayProbe, gatewayStatus));
        gatewayBar = gatewayPanel;
        gatewayBar.Dock = DockStyle.Top;
        keyPanel.Controls.Add(gatewayBar);
        var privacy = aiPrivacy = Muted(Loc.T("ai.privacy"));
        privacy.Dock = DockStyle.Top;

        transcript = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10f), Tag = "surface" };
        question = new FlatText { Width = 700 };
        sendButton = new FlatButton { Text = Loc.T("ai.send") };
        sendButton.SetPrimary(true);
        askPanel = new Panel { Dock = DockStyle.Bottom, AutoSize = true };
        askPanel.Controls.Add(Bar(shareData));
        askPanel.Controls.Add(Bar(question, sendButton));

        saveKey.Click += (_, _) =>
        {
            var key = keyBox.Value.Trim();
            bool gateway = KombosAssistant.IsRoute(host.Config.AiModel);
            if (gateway ? !KombosAssistant.ValidToken(key) : key.Length < 10)
            { if (gateway) transcript.Text = Loc.T("ai.gatewayInvalid"); return; }
            string encrypted;
            try { encrypted = SecretStore.Protect(key); }
            catch (System.Security.Cryptography.CryptographicException)
            { ShowAiSettingsFailure(); return; }
            if (CommitAiRoute(() =>
            {
                if (gateway) host.Config.KombosTokenProtected = encrypted;
                else host.Config.AiKeyProtected = encrypted;
            })) keyBox.Value = "";
        };
        removeKey.Click += (_, _) =>
        {
            CommitAiRoute(() =>
            {
                if (KombosAssistant.IsRoute(host.Config.AiModel)) host.Config.KombosTokenProtected = "";
                else host.Config.AiKeyProtected = "";
            });
        };
        modelBox.SelectedIndexChanged += (_, _) =>
        {
            if (aiSettingsSync) return;
            var model = AssistantRoutes[Math.Clamp(modelBox.SelectedIndex, 0, AssistantRoutes.Length - 1)];
            if (CommitAiRoute(() => host.Config.AiModel = model)) keyBox.Value = "";
        };
        gatewayPortBox.LostFocus += (_, _) =>
        {
            if (aiSettingsSync) return;
            if (!int.TryParse(gatewayPortBox.Value, out int port) || port is < 1024 or > 65535)
            { gatewayPortBox.Value = host.Config.KombosGatewayPort.ToString(); return; }
            if (port == host.Config.KombosGatewayPort && !aiSettingsWriteFailed) return;
            CommitAiRoute(() => host.Config.KombosGatewayPort = port);
        };
        shareData.CheckedChanged += (_, _) =>
        {
            if (aiSettingsSync) return;
            host.Config.AiShareData = shareData.Checked;
            if (!shareData.Checked) ResetConversation();
            if (!host.TrySaveConfig())
            {
                ForgetShareConsent();
                ShowAiSettingsFailure();
            }
        };
        sendButton.Click += async (_, _) => await SendAsync();
        page.Controls.Add(transcript);
        page.Controls.Add(askPanel);
        page.Controls.Add(privacy);
        page.Controls.Add(keyPanel);
        page.Controls.Add(intro);
        UpdateAiState();
        return page;
    }

    private void UpdateAiState()
    {
        bool gateway = KombosAssistant.IsRoute(host.Config.AiModel);
        gatewayBar.Visible = gateway;
        aiIntro.Text = Loc.T(gateway ? "ai.introGateway" : "ai.intro");
        var credentialLabel = (Label)credentialRow.Controls[0];
        credentialLabel.Text = Loc.T(gateway ? "ai.gatewayToken" : "ai.keyLabel");
        credentialLabel.Width = TextRenderer.MeasureText(credentialLabel.Text, credentialLabel.Font).Width + 12;
        var secret = SecretStore.Unprotect(ActiveProtectedKey);
        var hasKey = gateway ? KombosAssistant.ValidToken(secret) && host.Config.KombosGatewayPort is >= 1024 and <= 65535 : secret.Length > 0;
        saveKey.Text = Loc.T(gateway ? "ai.gatewaySave" : "ai.saveKey");
        aiPrivacy.Text = Loc.T(gateway ? "ai.privacyGateway" : "ai.privacy");
        gatewayProbe.Enabled = gateway && hasKey && !probeRequest.Busy && !aiSettingsWriteFailed;
        askPanel.Visible = hasKey && !aiSettingsWriteFailed;
        saveKey.Visible = !hasKey;
        removeKey.Visible = hasKey;
        keyBox.Visible = !hasKey;
        credentialRow.Visible = !hasKey;
        if (!hasKey && transcript.TextLength == 0) transcript.Text = Loc.T(gateway ? "ai.noGateway" : "ai.noKey");
        else if (hasKey && IsCredentialHint(transcript.Text)) transcript.Clear();
    }

    // ---- news mood -------------------------------------------------------------------------------------------

    private ScoreBar moodBar = null!;
    private Label moodSummary = null!, moodNote = null!;
    private DataGridView moodShares = null!, moodHeadlines = null!;

    private static DataGridView NewGrid(params string[] columnKeys)
    {
        var grid = new DataGridView
        {
            ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false, BorderStyle = BorderStyle.None, EnableHeadersVisualStyles = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = Theme.Background, GridColor = Theme.Border, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            ColumnHeadersHeight = 30, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal
        };
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Surface, ForeColor = Theme.TextMuted, SelectionBackColor = Theme.Surface, SelectionForeColor = Theme.TextMuted, Font = new Font("Segoe UI Semibold", 9f) };
        grid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Background, ForeColor = Theme.Text, SelectionBackColor = FlatDraw.SurfaceHover, SelectionForeColor = Theme.Text };
        foreach (var key in columnKeys) grid.Columns.Add(key, Loc.T(key));
        return grid;
    }

    private Control BuildMoodPage()
    {
        var page = NewPage();
        moodSummary = new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(1000, 0), Font = new Font("Segoe UI Semibold", 10.5f), Margin = new Padding(0, 6, 0, 4), Dock = DockStyle.Top };
        moodBar = new ScoreBar { Dock = DockStyle.Top, Height = 20 };
        moodNote = Muted(Loc.T("mood.note"));
        moodNote.Dock = DockStyle.Bottom;
        moodShares = NewGrid("mood.col.share", "mood.col.count", "mood.col.mood");
        moodShares.Dock = DockStyle.Left;
        moodShares.Width = 360;
        moodShares.Columns[1].FillWeight = 40; moodShares.Columns[2].FillWeight = 55;
        moodHeadlines = NewGrid("mood.col.mood", "mood.col.headline", "mood.col.source");
        moodHeadlines.Dock = DockStyle.Fill;
        moodHeadlines.Columns[0].FillWeight = 32; moodHeadlines.Columns[1].FillWeight = 100; moodHeadlines.Columns[2].FillWeight = 26;
        var spacer = new Panel { Dock = DockStyle.Left, Width = 12 };
        page.Controls.Add(moodHeadlines);
        page.Controls.Add(spacer);
        page.Controls.Add(moodShares);
        page.Controls.Add(moodNote);
        page.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
        page.Controls.Add(moodBar);
        page.Controls.Add(moodSummary);
        return page;
    }

    private static string MoodText(double score) => Loc.T(NewsSentiment.Classify(score) switch { Mood.Positive => "mood.positive", Mood.Negative => "mood.negative", _ => "mood.neutral" });

    private static Color MoodColor(double score) => NewsSentiment.Classify(score) switch { Mood.Positive => ChartColors.Up, Mood.Negative => ChartColors.Down, _ => Theme.TextMuted };

    private void FillMood()
    {
        var news = host.RecentNews.Where(n => n.Kind == NewsItemKind.News).ToList();
        moodShares.Rows.Clear();
        moodHeadlines.Rows.Clear();
        if (news.Count == 0)
        {
            moodSummary.Text = Loc.T("mood.none");
            moodBar.Value = 50;
            return;
        }
        var scored = news.Select(n => (Item: n, Score: NewsSentiment.ScoreOf(n))).ToList();
        var average = scored.Average(x => x.Score);
        var good = scored.Count(x => NewsSentiment.Classify(x.Score) == Mood.Positive);
        var bad = scored.Count(x => NewsSentiment.Classify(x.Score) == Mood.Negative);
        moodSummary.Text = Loc.T("mood.overall", MoodText(average), average.ToString("+0.00;-0.00;0.00"), news.Count, good, scored.Count - good - bad, bad);
        moodBar.Value = (average + 1) * 50;
        foreach (var share in NewsSentiment.PerShare(news, host.Config.Watchlist))
        {
            var row = moodShares.Rows[moodShares.Rows.Add($"{share.Instrument.Symbol} — {share.Instrument.DisplayName(Loc.IsGreek)}", share.Headlines, $"{MoodText(share.Average)} ({share.Average:+0.00;-0.00;0.00})")];
            row.Cells[2].Style.ForeColor = MoodColor(share.Average);
        }
        foreach (var (item, score) in scored.OrderByDescending(x => Math.Abs(x.Score)).ThenByDescending(x => x.Item.PublishedAt).Take(60))
        {
            var row = moodHeadlines.Rows.Add($"{MoodText(score)} ({score:+0.00;-0.00;0.00})", item.Title, item.Source);
            moodHeadlines.Rows[row].Cells[0].Style.ForeColor = MoodColor(score);
        }
    }

    private string DataBlock()
    {
        var sb = new StringBuilder();
        var store = host.QuoteService.Store;
        var greek = Loc.IsGreek;
        var rates = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase) { ["EUR"] = 1m };
        var portfolio = host.Config.Portfolio;
        if (portfolio.Count > 0)
        {
            sb.AppendLine("Portfolio (symbol, quantity, average price, currency):");
            foreach (var p in portfolio.Take(60)) sb.AppendLine($"- {p.Symbol} {p.Quantity} @ {p.AvgCost} {p.Currency}");
        }
        sb.AppendLine("Latest prices (symbol, price, change %, RSI14):");
        foreach (var (inst, q) in host.QuoteService.LastQuotes.Take(80))
        {
            var rsi = Technical.Rsi(store.History(inst.StoreKey).ToList());
            sb.AppendLine($"- {inst.Symbol} {q.Price} {(q.ChangePercent is { } c ? c.ToString("+0.00;-0.00") + "%" : "n/a")} RSI {(rsi is { } r ? r.ToString("0") : "n/a")}");
        }
        var fg = FearGreed.Compute(items.Select(i => (IReadOnlyList<decimal>)store.Candles(i.Code).Select(c => c.Close).ToList()).ToList());
        if (fg.Score is { } s) sb.AppendLine($"Fear and greed gauge of the watched instruments (0 fear - 100 greed): {s:0}");
        _ = greek; _ = rates;
        return sb.ToString();
    }

    private void ForgetShareConsent()
    {
        probeRequest.Cancel();
        gatewayStatus.Text = "";
        aiSettingsSync = true;
        try { shareData.Checked = false; host.Config.AiShareData = false; }
        finally { aiSettingsSync = false; }
        ResetConversation();
    }

    private void ShowAiSettingsFailure()
    {
        aiSettingsWriteFailed = true;
        ForgetShareConsent();
        UpdateAiState();
        transcript.Text = Loc.T("settings.unsavedChanges") + " — " + Loc.T("ai.settingsWriteFailed");
    }

    private bool CommitAiRoute(Action change)
    {
        var c = host.Config;
        var previous = (c.AiModel, c.KombosGatewayPort, c.KombosTokenProtected, c.AiKeyProtected);
        ForgetShareConsent();
        change();
        if (host.TrySaveConfig())
        {
            aiSettingsWriteFailed = false;
            UpdateAiState();
            return true;
        }
        // Keep the durable route; never restore consent or permit a send on failed storage.
        (c.AiModel, c.KombosGatewayPort, c.KombosTokenProtected, c.AiKeyProtected) = previous;
        aiSettingsSync = true;
        try
        {
            modelBox.SetItems(AssistantRoutes, Math.Max(0, Array.IndexOf(AssistantRoutes, c.AiModel)));
            gatewayPortBox.Value = c.KombosGatewayPort.ToString();
        }
        finally { aiSettingsSync = false; }
        ShowAiSettingsFailure();
        return false;
    }

    private async Task ProbeGatewayAsync()
    {
        if (analysisReleased || IsDisposed || Disposing || probeRequest.Busy || aiSettingsWriteFailed) return;
        var model = host.Config.AiModel;
        var port = host.Config.KombosGatewayPort;
        var protectedKey = ActiveProtectedKey;
        var token = SecretStore.Unprotect(protectedKey);
        if (!KombosAssistant.IsRoute(model) || !KombosAssistant.ValidToken(token) || port is < 1024 or > 65535) return;
        using var lease = probeRequest.Start();
        gatewayProbe.Enabled = false;
        gatewayStatus.Text = Loc.T("ai.gatewayChecking");
        try
        {
            var available = await KombosAssistant.IsAvailableAsync(token, model, port, lease.Token);
            if (probeRequest.IsCurrent(lease) && !analysisReleased && !IsDisposed && !Disposing &&
                model == host.Config.AiModel && port == host.Config.KombosGatewayPort &&
                string.Equals(protectedKey, ActiveProtectedKey, StringComparison.Ordinal))
                gatewayStatus.Text = Loc.T(available ? "ai.gatewayCheckOk" : "ai.gatewayCheckFail");
        }
        catch (OperationCanceledException) when (lease.IsCancellationRequested) { }
        finally
        {
            if (probeRequest.Complete(lease) && !analysisReleased && !IsDisposed && !Disposing)
                UpdateAiState();
        }
    }

    private void ResetConversation()
    {
        askRequest.Cancel();
        conversation.Clear();
        conversationContainsSharedData = false;
        transcript.Clear();
        sendButton.Enabled = true;
    }

    internal async Task SendAsync(Func<string, string, string, IReadOnlyList<AiMessage>, CancellationToken, Task<string>>? ask = null)
    {
        if (analysisReleased || IsDisposed || Disposing || askRequest.Busy || aiSettingsWriteFailed) return;
        var text = question.Value.Trim();
        if (!host.Config.AiShareData && conversationContainsSharedData) ResetConversation();
        var model = host.Config.AiModel;
        var port = host.Config.KombosGatewayPort;
        var protectedKey = ActiveProtectedKey;
        var key = SecretStore.Unprotect(protectedKey);
        if (text.Length == 0 || key.Length == 0 || !sendButton.Enabled) return;
        // An imported configuration must not silently enable sharing or send to an invalid gateway.
        if (KombosAssistant.IsRoute(model) && (!KombosAssistant.ValidToken(key) || port is < 1024 or > 65535)) return;
        using var lease = askRequest.Start();
        bool Current() => askRequest.IsCurrent(lease) && !analysisReleased && !IsDisposed && !Disposing;
        sendButton.Enabled = false;
        question.Value = "";
        Append(Loc.T("ai.you"), text);
        var message = new AiMessage("user", text);
        conversation.Add(message);
        Append(Loc.T("ai.assistant"), Loc.T("ai.thinking"));
        try
        {
            var share = host.Config.AiShareData;
            if (share) LoadItems();
            conversationContainsSharedData |= share;
            var system = AiAssistant.SystemPrompt(Loc.IsGreek, share ? DataBlock() : null);
            // Keep complete user/assistant turns; do not start a bounded request with an orphaned assistant reply.
            var history = conversation.TakeLast(19).ToList();
            var answer = ask != null
                ? await ask(key, model, system, history, lease.Token)
                : KombosAssistant.IsRoute(model)
                    ? await KombosAssistant.AskAsync(key, model, system, history, lease.Token, port)
                    : await AiAssistant.AskAsync(key, model, system, history, lease.Token);
            if (!Current()) return;
            if ((!host.Config.AiShareData && conversationContainsSharedData) ||
                !string.Equals(protectedKey, ActiveProtectedKey, StringComparison.Ordinal) ||
                !string.Equals(model, host.Config.AiModel, StringComparison.Ordinal) || port != host.Config.KombosGatewayPort)
            { ResetConversation(); return; }
            conversation.Add(new AiMessage("assistant", answer));
            if (conversation.Count > 20) conversation.RemoveRange(0, conversation.Count - 20);
            ReplaceLast(answer);
        }
        catch (AiException ex)
        {
            if (!Current()) return;
            if ((!host.Config.AiShareData && conversationContainsSharedData) ||
                !string.Equals(protectedKey, ActiveProtectedKey, StringComparison.Ordinal) ||
                !string.Equals(model, host.Config.AiModel, StringComparison.Ordinal) || port != host.Config.KombosGatewayPort)
            { ResetConversation(); return; }
            if (conversation.Count > 0 && ReferenceEquals(conversation[^1], message)) conversation.RemoveAt(conversation.Count - 1);
            ReplaceLast(Loc.T("ai.error", ex.Message));
        }
        catch (OperationCanceledException) when (lease.IsCancellationRequested) { }
        finally
        {
            if (askRequest.Complete(lease) && !IsDisposed && !Disposing) sendButton.Enabled = true;
        }
    }

    private static bool IsCredentialHint(string text) =>
        text == Loc.T("ai.noKey") || text == Loc.T("ai.noGateway") || text == Loc.T("ai.gatewayInvalid");

    private void Append(string who, string text)
    {
        if (IsCredentialHint(transcript.Text)) transcript.Clear();
        transcript.AppendText((transcript.TextLength > 0 ? "\r\n\r\n" : "") + who + ":\r\n" + text);
    }

    /// <summary>Replaces the text of the last block (the "thinking" line) with the answer or the error.</summary>
    private void ReplaceLast(string text)
    {
        var marker = Loc.T("ai.assistant") + ":\r\n";
        var at = transcript.Text.LastIndexOf(marker, StringComparison.Ordinal);
        if (at < 0) { Append(Loc.T("ai.assistant"), text); return; }
        transcript.Text = transcript.Text[..(at + marker.Length)] + text.Replace("\n", "\r\n");
        transcript.SelectionStart = transcript.TextLength;
        transcript.ScrollToCaret();
    }
}
