using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// One window for the 0.30.0 analytics (N07, N09, N11-N16, N19-N30, N39). Every view only reads data the program already holds (news in memory or the
/// opt-in local archive, stored prices, the ledger, the imported calendar), except explicitly requested BLS monthly observations. Nothing is investment advice.
/// </summary>
public sealed class AnalyticsForm : Form
{
    private enum View { Entities, Relations, Coverage, Trend, Places, Mosaic, Heatmap, Risk, Allocation, NearMoves, Calendar, Search, Changes, Indicators }

    private readonly TickerHost host;
    private readonly FlatComboBox views = new() { Width = 300 };
    private readonly FlatText box = new() { Width = 240 };
    private readonly FlatText benchmark = new() { Width = 180 };
    private readonly FlatComboBox category = new() { Width = 190 };
    private readonly FlatComboBox calendarPeriod = new() { Width = 200 };
    private readonly FlatButton loadIndicators = new();
    private readonly FlatButton addEntityTopic = new(){Name="analytics-add-entity-topic",Enabled=false};
    private readonly FlatButton openEvidence=new(){Name="analytics-open-evidence",Enabled=false};
    private readonly ContextMenuStrip evidenceMenu=new();
    private readonly FlatButton loadEurostatIndicators = new();
    private readonly FlatComboBox indicatorSeries = new() { Width = 250 };
    private static readonly string[] IndicatorIds = { EconomicCalendar.BlsCpiSeries, EconomicCalendar.BlsUnemploymentSeries,
        EconomicCalendar.EurostatInflationSeries, EconomicCalendar.EurostatUnemploymentSeries };
    private IReadOnlyList<EconomicObservation> indicatorChart = Array.Empty<EconomicObservation>();
    private CancellationTokenSource? indicatorRequest;
    private IReadOnlyList<EconomicObservation> observations = Array.Empty<EconomicObservation>();
    private DateTimeOffset? observationFetchedAt;
    private DateTimeOffset? eurostatFetchedAt;
    private bool blsIndicatorsBlocked, eurostatIndicatorsBlocked;
    private readonly CheckBox archive = new() { AutoSize = true, Margin = new Padding(8, 8, 8, 0) };
    private readonly ListView lines = new() { Dock = DockStyle.Fill, View = System.Windows.Forms.View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false };
    private readonly Panel canvas = new() { Dock = DockStyle.Fill, Visible = false, AutoScroll = true };
    private readonly Label note = new() { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(8, 4, 8, 4) };
    private bool fittingColumns, manualColumnWidths;
    private readonly List<string?> links = new();
    private sealed record VisualTile(string Title, string Detail, string Foot, double? Value);
    private readonly List<VisualTile> tiles = new();
    // Near-move tiles have a header followed by evidence rows. Other tile
    // views retain their existing one-to-one mapping.
    private readonly List<int> nearMoveRows=new();
    private readonly List<string> nearMoveKeys=new();

    // the data of the drawn views (N11-N14)
    private IReadOnlyList<NewsEntity> entities = Array.Empty<NewsEntity>();
    private IReadOnlyList<PlaceCount> places = Array.Empty<PlaceCount>();
    private IReadOnlyList<EntityLink> relations = Array.Empty<EntityLink>();
    private readonly Dictionary<int,string> placeRows=new();
    private IReadOnlyList<TrendBucket> trend = Array.Empty<TrendBucket>();
    private View drawing;
    private bool rebuildingRisk;
    private readonly DrawdownChart riskChart=new(){Dock=DockStyle.Fill,Visible=false};
    private sealed record RiskRow(string Key,string Label,IReadOnlyList<DrawdownObservation> Path,IReadOnlyList<EconomicEvent> Events);
    private readonly Dictionary<int,RiskRow> riskRows=new();


    public AnalyticsForm(TickerHost host)
    {
        this.host = host;
        Text = Loc.T("intelR5.analytics") + " — " + Loc.T("app.name");
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1040, 660);
        MinimumSize = new Size(720, 460);
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleMode = AutoScaleMode.Dpi;
        RightToLeft = Loc.IsRtl ? RightToLeft.Yes : RightToLeft.No;
        RightToLeftLayout = Loc.IsRtl;
        lines.RightToLeftLayout = Loc.IsRtl;
        views.SetItems(new[]
        {
            Loc.T("analyticsR5.people"), Loc.T("analyticsR5.relations"), Loc.T("analyticsR5.coverage"),
            Loc.T("analyticsR5.trend"), Loc.T("analyticsR5.geography"), Loc.T("analyticsR5.mosaic"),
            Loc.T("analyticsR5.heatmap"), Loc.T("analyticsR5.risk"),
            Loc.T("analyticsR5.allocation"), Loc.T("analyticsR5.moves"),
            Loc.T("analyticsR5.calendar"),
            Loc.T("analyticsR5.archive"), Loc.T("analyticsR5.changes"),
            Loc.T("analyticsR5.indicators")
        }, 0);
        views.SelectedIndexChanged += (_, _) => { if (views.SelectedIndex != (int)View.Indicators) indicatorRequest?.Cancel(); Reload(); };
        loadIndicators.Text = Loc.T("analyticsR5.fetchBls");
        loadIndicators.Click += async (_, _) => await LoadIndicatorsAsync(false);
        loadEurostatIndicators.Text = Loc.T("analyticsR5.fetchEuro");
        loadEurostatIndicators.Click += async (_, _) => await LoadIndicatorsAsync(true);
        indicatorSeries.SetItems(new[] { Loc.T("analyticsR5.usCpi"), Loc.T("analyticsR5.usJobs"),
            Loc.T("analyticsR5.euInflation"), Loc.T("analyticsR5.euJobs") }, 0);
        indicatorSeries.AccessibleName = Loc.T("analyticsR5.series");
        indicatorSeries.SelectedIndexChanged += (_, _) => Reload();
        indicatorSeries.Visible = false;
        loadEurostatIndicators.Visible = false;
        loadIndicators.Visible = false;
        VisibleChanged += (_, _) => { if (!Visible) indicatorRequest?.Cancel(); };
        box.TextValueChanged += (_, _) => Reload();
        benchmark.TextValueChanged += (_, _) => Reload();
        box.AccessibleName = Loc.T("analyticsR5.search");
        benchmark.AccessibleName = Loc.T("analyticsR5.benchmark");
        category.SetItems(new[] { Loc.T("analyticsR5.all"), Loc.T("calendar.category.results"), Loc.T("calendar.category.ex"), Loc.T("calendar.category.pay"), Loc.T("calendar.category.macro") }, 0);
        category.SelectedIndexChanged += (_, _) => Reload();
        calendarPeriod.SetItems(new[] { Loc.T("econR5.nextDays", 90), Loc.T("econR5.previousDays", 30),
            Loc.T("econR5.previousDays", 90) }, 0);
        calendarPeriod.AccessibleName = Loc.T("analyticsR5.period");
        calendarPeriod.SelectedIndexChanged += (_, _) => Reload();
        archive.Text = Loc.T("analyticsR5.archiveToggle");
        archive.Checked = host.Config.ArchiveNews;
        archive.CheckedChanged += (_, _) => SetArchive(archive.Checked);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 112, Padding = new Padding(10, 8, 8, 0), WrapContents = true, AutoScroll = true };
        addEntityTopic.Text=Loc.T("settingsR5.addTopic");
        addEntityTopic.AccessibleName=addEntityTopic.Text;
        addEntityTopic.Click+=(_,_)=>SaveSelectedEntity();
        openEvidence.Text=Loc.T("btn.open")+" · "+Loc.T("intelR5.source");
        openEvidence.AccessibleName=openEvidence.Text;
        openEvidence.Click+=(_,_)=>OpenSelected();
        bar.Controls.AddRange(new Control[] { views, box, benchmark, category, calendarPeriod, archive, loadIndicators, loadEurostatIndicators, indicatorSeries,addEntityTopic,openEvidence });
        lines.Columns.Add(Loc.T("analyticsR5.item"), 520);
        lines.Columns.Add(Loc.T("analyticsR5.figures"), 460);
        lines.ClientSizeChanged += (_, _) => FitColumns();
        lines.ColumnWidthChanged += (_, _) => { if (!fittingColumns && lines.IsHandleCreated) manualColumnWidths = true; };
        lines.AccessibleName = Loc.T("analyticsR5.results");
        lines.OwnerDraw = true;   // the column headers follow the theme too
        lines.DrawColumnHeader += (_, e) =>
        {
            using var back = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Control : Theme.Background);
            e.Graphics.FillRectangle(back, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text, Font, Rectangle.Inflate(e.Bounds, -6, 0), SystemInformation.HighContrast ? SystemColors.ControlText : Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };
        lines.DrawItem += (_, e) => e.DrawDefault = true;
        lines.DrawSubItem += (_, e) => e.DrawDefault = true;
        lines.DoubleClick += (_, _) => OpenSelected();
        lines.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { OpenSelected(); e.Handled = true; } };
        canvas.Paint += PaintTiles;
        canvas.AccessibleName = Loc.T("analyticsR5.results");
        canvas.MouseClick += (_, e) =>
        {
            if(e.Button!=MouseButtons.Left)return;
            if(drawing==View.Entities)
            {
                var index=EntityIndexAt(canvas.ClientRectangle,EntityRowHeight,canvas.AutoScrollPosition.Y,entities.Count,e.Location);
                if(index>=0&&index<lines.Items.Count)
                {
                    lines.SelectedIndices.Clear();lines.Items[index].Selected=true;lines.Items[index].EnsureVisible();
                    canvas.Invalidate();
                }
                return;
            }
            if(drawing==View.Relations)
            {
                int selected=lines.SelectedIndices.Count==1?lines.SelectedIndices[0]:-1;
                var layout=CurrentRelationLayout(selected);
                int index=RelationIndexAt(relations,layout.Nodes,layout.Area,e.Location,selected,
                    Math.Max(5,6*DeviceDpi/96));
                if(index>=0&&index<lines.Items.Count)
                {
                    lines.SelectedIndices.Clear();
                    lines.Items[index].Selected=true;
                    lines.Items[index].EnsureVisible();
                    canvas.Invalidate();
                }
                return;
            }
            if(drawing==View.Trend)
            {
                var index=TrendIndexAt(TrendPlot(),e.Location,trend.Count,Loc.IsRtl);
                if(index>=0&&index<lines.Items.Count)
                {
                    lines.SelectedIndices.Clear();
                    lines.Items[index].Selected=true;
                    lines.Items[index].EnsureVisible();
                    canvas.Invalidate();
                }
                return;
            }
            if(drawing==View.Indicators)
            {
                var index=IndicatorIndexAt(IndicatorPlot(),e.Location,indicatorChart);
                if(index>=0&&index<lines.Items.Count)
                {
                    int row=indicatorChart.Count-1-index;
                    lines.SelectedIndices.Clear();
                    lines.Items[row].Selected=true;
                    lines.Items[row].EnsureVisible();
                    canvas.Invalidate();
                }
                return;
            }
            if(drawing==View.Places)
            {
                var layout=GeographyLayout(canvas.ClientRectangle,Font.Height,Continents.Order.Count());
                var index=GeographyLegendIndexAt(layout.Map,layout.Columns,layout.RowHeight,Continents.Order.Count(),Loc.IsRtl,e.Location);
                if(index>=0)
                {
                    var key=Continents.Key(Continents.Order.ElementAt(index));
                    var row=placeRows.Where(p=>string.Equals(p.Value,key,StringComparison.OrdinalIgnoreCase))
                        .Select(p=>p.Key).DefaultIfEmpty(-1).Min();
                    if(row>=0&&row<lines.Items.Count)
                    {
                        lines.SelectedIndices.Clear();
                        lines.Items[row].Selected=true;
                        lines.Items[row].EnsureVisible();
                        canvas.Invalidate();
                    }
                }
                return;
            }
            if (drawing is not (View.Heatmap or View.Mosaic or View.NearMoves)) return;
            for (int i = 0; i < tiles.Count; i++)
            {
                var bounds = TileBounds(i);
                bounds.Offset(0, canvas.AutoScrollPosition.Y);
                if (!bounds.Contains(e.Location)) continue;
                int row=TileEvidenceRow(i);
                if(row<0||row>=lines.Items.Count)break;
                lines.SelectedIndices.Clear();
                lines.Items[row].Selected = true;
                lines.Items[row].EnsureVisible();
                canvas.Invalidate();
                break;
            }
        };
        canvas.Controls.Add(riskChart);
        lines.SelectedIndexChanged += (_, _) => { if(drawing==View.Risk&&!rebuildingRisk)UpdateRiskChart();
            addEntityTopic.Enabled=drawing==View.Entities&&lines.SelectedIndices.Count==1&&
                IsEntityRow(lines.SelectedIndices[0],entities.Count);
            if(addEntityTopic.Enabled)
            {
                var index=lines.SelectedIndices[0];
                var top=8+index*EntityRowHeight;
                var visibleTop=-canvas.AutoScrollPosition.Y;
                if(top<visibleTop)canvas.AutoScrollPosition=new Point(0,top);
                else if(top+EntityRowHeight>visibleTop+canvas.ClientSize.Height)
                    canvas.AutoScrollPosition=new Point(0,Math.Max(0,top+EntityRowHeight-canvas.ClientSize.Height));
            }
            openEvidence.Enabled=SelectedEvidenceLinks().Count>0;
            canvas.Invalidate(); };
        host.QuotesUpdated += RefreshMarketPresentation;
        Controls.Add(lines); Controls.Add(canvas); Controls.Add(note); Controls.Add(bar);
        Theme.Changed += ApplyLook;
        FormClosed += (_, _) => { indicatorRequest?.Cancel(); Theme.Changed -= ApplyLook; };
        Shown += (_, _) => { ApplyLook(); Reload(); FitColumns(); };
    }

    internal static (int Name, int Detail) ColumnWidths(int available)
    {
        var width = Math.Max(0, available);
        var name = (int)((long)width * 45 / 100);
        return (name, width - name);
    }

    private void ApplyLook()
    {
        if (IsDisposed) return;
        BackColor = Theme.Background; ForeColor = Theme.Text;
        lines.BackColor = canvas.BackColor = Theme.Surface; lines.ForeColor = Theme.Text;
        note.ForeColor = Theme.TextMuted; archive.ForeColor = Theme.Text;
        canvas.Invalidate();riskChart.Invalidate();
    }

    private void SetArchive(bool on)
    {
        if (host.Config.ArchiveNews == on) return;
        host.Config.ArchiveNews = on;
        if (!host.TrySaveConfig()) { host.Config.ArchiveNews = !on; archive.Checked = !on; note.Text = Loc.T("analyticsR5.savedFailed"); return; }
        if (on) host.Archive.Observe(host.RecentNews, DateTimeOffset.UtcNow);
        else host.Archive.Clear();   // switching it off removes what was kept
        Reload();
    }

    private void Add(string name, string detail, string? url = null)
    {
        lines.Items.Add(new ListViewItem(new[] { name, detail }));
        links.Add(url);
    }

    internal static int ViewCount => Enum.GetValues<View>().Length;

    internal void ShowView(int index) { views.SelectedIndex = index; Reload(); }

    internal void Reload()
    {
        if (IsDisposed) return;
        evidenceMenu.Close();openEvidence.Enabled=false;
        var view = (View)Math.Max(0, views.SelectedIndex);
        box.Visible = view is View.Trend or View.Search or View.NearMoves;
        box.AccessibleName=Loc.T(view==View.NearMoves?"analyticsR5.item":"analyticsR5.search");
        addEntityTopic.Visible=view==View.Entities;
        addEntityTopic.Enabled=false;
        benchmark.Visible = view == View.Risk;
        category.Visible = calendarPeriod.Visible = view == View.Calendar;
        archive.Visible = view is View.Search or View.Changes;
        loadIndicators.Visible = loadEurostatIndicators.Visible = indicatorSeries.Visible = view == View.Indicators;
        var drawn = view is View.Heatmap or View.Mosaic or View.NearMoves;                       // tiles only
        var picture = drawn || view is View.Entities or View.Places or View.Relations or View.Trend or View.Indicators or View.Risk;
        var previousRiskKey=drawing==View.Risk&&lines.SelectedIndices.Count==1&&riskRows.TryGetValue(lines.SelectedIndices[0],out var oldRisk)?oldRisk.Key:null;
        int previousIndex=lines.SelectedIndices.Count==1?lines.SelectedIndices[0]:-1;
        int previousTile=drawing==View.NearMoves&&view==View.NearMoves
            ?NearMoveTileForRow(nearMoveRows,previousIndex,lines.Items.Count):-1;
        string? previousMoveKey=previousTile>=0&&previousTile<nearMoveKeys.Count?nearMoveKeys[previousTile]:null;
        string? previousMoveUrl=previousMoveKey is not null&&previousIndex>=0&&previousIndex<links.Count
            ?links[previousIndex]:null;
        string? previousEntity=drawing==View.Entities&&view==View.Entities&&IsEntityRow(previousIndex,entities.Count)
            ?entities[previousIndex].Name:null;
        EntityLink? previousRelation=drawing==View.Relations&&view==View.Relations&&IsEntityRow(previousIndex,relations.Count)
            ?relations[previousIndex]:null;
        EconomicObservation? previousObservation=null;
        if(drawing==View.Indicators&&view==View.Indicators&&lines.SelectedIndices.Count==1)
        {
            int index=indicatorChart.Count-1-lines.SelectedIndices[0];
            if(index>=0&&index<indicatorChart.Count)previousObservation=indicatorChart[index];
        }
        drawing = view;
        canvas.AccessibleDescription="";
        canvas.Visible = picture; lines.Visible = true;
        riskChart.Visible=view==View.Risk;
        lines.Dock = picture ? DockStyle.Bottom : DockStyle.Fill;
        // docking runs from the back of the z-order: the list must dock before the drawing that fills the rest
        Controls.SetChildIndex(canvas, 0);
        Controls.SetChildIndex(lines, picture ? 1 : 0);
        if (picture) lines.Height = Math.Max(140, ClientSize.Height * 2 / 5);
        entities = Array.Empty<NewsEntity>();
        places = Array.Empty<PlaceCount>(); relations = Array.Empty<EntityLink>(); trend = Array.Empty<TrendBucket>();
        indicatorChart = Array.Empty<EconomicObservation>();
        rebuildingRisk=true;
        lines.BeginUpdate();
        riskRows.Clear(); placeRows.Clear(); lines.Items.Clear(); links.Clear(); tiles.Clear(); nearMoveRows.Clear(); nearMoveKeys.Clear();
        var news = host.RecentNews;
        note.Text = Loc.T("analyticsDetail.disclaimer");
        try
        {
            switch (view)
            {
                case View.Entities:
                    entities=NewsAnalytics.Entities(news);
                    foreach (var e in entities)
                        Add(e.Name, Loc.T("intelDetail.coverage", e.Reports, e.Publishers), e.Links.FirstOrDefault());
                    note.Text = Loc.T("analyticsDetail.names");
                    break;
                case View.Relations:
                    relations = NewsAnalytics.Relations(news);
                    foreach (var l in relations) Add($"{l.A}  ↔  {l.B}", Loc.T("analyticsDetail.shared", l.Reports), l.Links.FirstOrDefault());
                    break;
                case View.Coverage:
                    foreach (var c in NewsAnalytics.Coverage(news)) Add(c.Headline, Loc.T("intelDetail.reports", c.Reports, c.Publishers, $"{c.Latest.ToLocalTime():dd/MM HH:mm}"));
                    break;
                case View.Trend:
                    trend = NewsAnalytics.Trend(news, box.Value, DateTimeOffset.Now);
                    foreach (var t in trend)
                        Add(t.Start.ToLocalTime().ToString("dd/MM/yyyy HH:mm"), Loc.T("intelDetail.reports", t.Reports, t.Publishers, ""));
                    note.Text = string.IsNullOrWhiteSpace(box.Value)
                        ? Loc.T("analyticsDetail.termPrompt")
                        : Loc.T("analyticsDetail.termCounts");
                    break;
                case View.Places:
                    places = NewsAnalytics.Places(news);
                    foreach (var g in places.GroupBy(p => p.ContinentKey).OrderByDescending(g => g.Sum(p => p.Reports)))
                    {
                        placeRows[lines.Items.Count]=g.Key;
                        Add("▸ " + Loc.T("world.continent") + ": " + Loc.T("continent." + g.Key), g.Sum(p => p.Reports).ToString());
                        foreach (var p in g)
                        {
                            placeRows[lines.Items.Count]=g.Key;
                            Add("     " + p.CountryName, new string('■', Math.Min(40, p.Reports)) + "  " + p.Reports);
                        }
                    }
                    note.Text = Loc.T("analyticsDetail.geographyNote");
                    break;
                case View.Mosaic:
                    foreach (var c in NewsAnalytics.Coverage(news, 40))
                    {
                        var foot = c.Latest.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
                        var detail = Loc.T("intelDetail.reports", c.Reports, c.Publishers, foot);
                        tiles.Add(new VisualTile(c.Headline, Loc.T("evidence.groups", c.Publishers), foot, null));
                        Add(c.Headline, detail);
                    }
                    break;
                case View.Heatmap:
                    var now = DateTimeOffset.UtcNow;
                    var rows = host.QuoteService.LastDisplayQuotes;
                    if (rows.Count == 0) rows = host.Config.Watchlist.Where(i => i.Enabled)
                        .Select(i => new MarketDisplayQuote(i, null, false)).ToArray();
                    foreach (var row in rows.Take(100))
                    {
                        var inst = row.Instrument;
                        var quote = row.Quote;
                        var stale = row.IsStale(now);
                        var title = quote?.Basis == MarketPriceBasis.FuturesReference
                            ? quote.Symbol + " · " + Loc.T("widget.futures")
                            : inst.Symbol.Length > 0 ? inst.Symbol : inst.DisplayName(Loc.IsGreek);
                        var detail = quote is null ? Loc.T("widget.empty") :
                            $"{quote.Price:0.####} {inst.Unit}" +
                            (quote.ChangePercent is { } p ? $"  {p:+0.00;-0.00;0.00}%" : " · " + Loc.T("analyticsR5.noChange"));
                        var foot = quote is null ? row.Provider :
                            (stale ? "⚠ " + Loc.T("pk.stored.data") + " · " : quote.Delayed ? Loc.T("intelDetail.delayed") + " · " : "") +
                            quote.AsOf.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'") + " · " + row.Provider;
                        // Stale observations remain visible, but their old change
                        // never receives a current market heat colour.
                        tiles.Add(new VisualTile(title, detail, foot, stale ? null : (double?)quote?.ChangePercent));
                        Add(title, detail + " · " + foot, inst.Source == QuoteSource.Energy ? EiaDaily.PublicDailyReference : null);
                    }
                    note.Text = Loc.T("analyticsDetail.heatNote");
                    break;
                case View.Risk: FillRisk(); break;
                case View.Allocation: FillAllocation(); break;
                case View.NearMoves: FillNearMoves(news); break;
                case View.Calendar:
                    var wanted = category.SelectedIndex switch { 1 => "results", 2 => "dividend-ex", 3 => "dividend-pay", 4 => "macro", _ => null };
                    var past = calendarPeriod.SelectedIndex > 0;
                    var days = calendarPeriod.SelectedIndex == 1 ? 30 : 90;
                    foreach (var e in EconomicCalendar.Select(host.Config.EconomicEvents, DateTimeOffset.Now, days, 0, null, past: past, category: wanted))
                    {
                        var (forecastDelta, previousDelta) = past ? EconomicCalendar.ReleaseDeltas(e) : (null, null);
                        var differences = (forecastDelta is { } fd ? " · " + Loc.T("analyticsDetail.forecast", $"{fd:+0.####;-0.####;0}", e.Unit ?? "") : "")
                            + (previousDelta is { } pd ? " · " + Loc.T("analyticsDetail.previous", $"{pd:+0.####;-0.####;0}", e.Unit ?? "") : "");
                        Add(e.Title, $"{EconomicCalendar.DisplayDate(e,Loc.IsGreek)} · {e.Country} · {e.Source}" + (e.Period is { } per ? " · " + per : "") +
                            $" · A {e.Actual ?? "—"} / F {e.Forecast ?? "—"} / P {e.Previous ?? "—"}" + (e.Unit is { } u ? " " + u : "") + (e.Revised is { } r ? " · " + Loc.T("analyticsDetail.revised") + " " + r : "") + differences, e.Url);
                    }
                    note.Text = Loc.T("analyticsDetail.calendarNote");
                    break;
                case View.Indicators:
                    var seriesId = IndicatorIds[Math.Clamp(indicatorSeries.SelectedIndex, 0, IndicatorIds.Length - 1)];
                    indicatorChart = EconomicCalendar.ObservationSeries(observations, seriesId);
                    foreach (var o in indicatorChart.Reverse())
                    {
                        var source = IsEurostatObservation(o) ? "Eurostat" : "BLS";
                        Add(IndicatorName(o.SeriesId) + " · " + o.Month.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                            $"{o.Value:0.####} {IndicatorUnit(o)} · {source}" + (o.Footnote.Length > 0 ? " · " + o.Footnote : ""), o.SourceUrl);
                    }
                    note.Text = Loc.T("analyticsDetail.monthNote")
                        + (observationFetchedAt is { } fetched ? " · BLS: " + fetched.ToLocalTime().ToString("dd/MM HH:mm") : "")
                        + (eurostatFetchedAt is { } euFetched ? " · Eurostat: " + euFetched.ToLocalTime().ToString("dd/MM HH:mm") : "");
                    break;
                case View.Search:
                    if (!host.Config.ArchiveNews) note.Text = Loc.T("analyticsDetail.archiveOff");
                    var query = new NewsQuery(box.Value);
                    foreach (var n in host.Config.ArchiveNews ? host.Archive.SearchAvailable(news,query) : NewsSearch.Find(news, query)) Add(n.Title, $"{n.Source} · {n.PublishedAt.ToLocalTime():dd/MM HH:mm}", n.Url);
                    break;
                case View.Changes:
                    foreach (var c in host.Config.ArchiveNews ? host.Archive.Changes : Array.Empty<ArticleChange>())
                        Add(c.NewTitle, Loc.T("analyticsDetail.was", c.OldTitle, $"{c.SeenAt.ToLocalTime():dd/MM HH:mm}"), c.Url);
                    note.Text = Loc.T("analyticsDetail.changesNote");
                    break;
            }
            if ((drawn && tiles.Count == 0)||(view==View.Entities&&entities.Count==0)||(view==View.Relations&&relations.Count==0))
            { drawn = false; canvas.Visible = false; lines.Dock = DockStyle.Fill; }
            if (lines.Items.Count == 0) Add(Loc.T("analyticsR5.notEnough"), "");
        }
        finally { lines.EndUpdate(); rebuildingRisk=false; }
        if(view==View.Risk)
        {
            var preferred=riskRows.FirstOrDefault(r=>r.Value.Key==previousRiskKey);
            if(preferred.Value is null)preferred=riskRows.FirstOrDefault(r=>r.Value.Path.Count>1);
            if(preferred.Value is null)preferred=riskRows.FirstOrDefault();
            if(preferred.Value is not null){lines.Items[preferred.Key].Selected=true;lines.Items[preferred.Key].EnsureVisible();}
            UpdateRiskChart();
        }
        else riskChart.SetData("","",Array.Empty<DrawdownObservation>(),Array.Empty<EconomicEvent>());
        if(view==View.Indicators&&previousObservation is not null)
        {
            int row=IndicatorEvidenceRow(indicatorChart,previousObservation.SeriesId,previousObservation.Month);
            if(row>=0&&row<lines.Items.Count)
            {
                lines.Items[row].Selected=true;
                lines.Items[row].EnsureVisible();
            }
        }
        canvas.AutoScrollMinSize = drawn ? new Size(0, TileRows() * TileHeight + 12) :
            view==View.Entities&&entities.Count>0?new Size(0,entities.Count*EntityRowHeight+16):Size.Empty;
        int restored=view switch
        {
            View.Entities=>EntityEvidenceRow(entities,previousEntity),
            View.Relations=>RelationEvidenceRow(relations,previousRelation),
            View.NearMoves=>RestoreNearMoveRow(nearMoveKeys,nearMoveRows,links,previousMoveKey,previousMoveUrl),
            _=>-1
        };
        if(restored>=0&&restored<lines.Items.Count)
        {
            lines.Items[restored].Selected=true;
            lines.Items[restored].EnsureVisible();
        }
        if (canvas.Visible) canvas.Invalidate();
        FitColumns();
    }

    private IReadOnlyList<DatedClose> SeriesOf(string storeKey)=>
        MarketMetrics.Series(host.QuoteService.Store.Candles(QuoteHistoryKeys.ResolveLegacySpot(storeKey)));

    private IEnumerable<(string Key, string Label)> Instruments() =>
        host.Config.Portfolio.Select(p => (p.StoreKey, p.DisplayName(Loc.IsGreek)))
            .Concat(host.Config.Watchlist.Select(w => (w.StoreKey, w.Symbol.Length > 0 ? w.Symbol : w.DisplayName(Loc.IsGreek))))
            .GroupBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.First().Item2));

    private void FillRisk()
    {
        var bench = string.IsNullOrWhiteSpace(benchmark.Value) ? Array.Empty<DatedClose>() : SeriesOf(benchmark.Value.Trim());
        DateOnly? periodFrom = null, periodTo = null;
        foreach (var (key, label) in Instruments().Take(60))
        {
            var series = MarketMetrics.Series(host.QuoteService.Store.Candles(QuoteHistoryKeys.ResolveLegacySpot(key)),rejectConflictingDays:true);
            var vol = MarketMetrics.AnnualisedVolatility(series);
            var dd = MarketMetrics.MaxDrawdown(series);
            var text = vol is null ? Loc.T("analyticsDetail.samples", series.Count)
                : Loc.T("analyticsDetail.volatility", $"{vol.AnnualisedPercent:0.0}", vol.Returns);
            if (dd is not null) text += " · " + Loc.T("analyticsDetail.drawdown", $"{dd.Percent:0.0}");
            if (bench.Count > 0 && MarketMetrics.Compare(series, bench) is { } c)
            {
                text += " · " + Loc.T("analyticsDetail.benchmark", $"{c.SeriesPercent:+0.0;-0.0}", $"{c.BenchmarkPercent:+0.0;-0.0}", c.CommonDays);
                periodFrom = periodFrom is { } f && f < c.From ? f : c.From;
                periodTo = periodTo is { } t2 && t2 > c.To ? t2 : c.To;
            }
            var path=MarketMetrics.DrawdownPath(series);
            var calendar=path.Count>1?EconomicCalendar.InPeriod(host.Config.EconomicEvents,path[0].Day,path[^1].Day,50):Array.Empty<EconomicEvent>();
            riskRows[lines.Items.Count]=new(key,label,path,calendar);
            Add(label, text);
        }
        // Event-linked context for the compared period, from the local calendar only (no extra request, no inference).
        if (periodFrom is { } from && periodTo is { } to)
        {
            var events = EconomicCalendar.InPeriod(host.Config.EconomicEvents, from, to);
            var heading = Loc.T("analyticsDetail.eventsPeriod", from.ToString("yyyy-MM-dd"), to.ToString("yyyy-MM-dd"));
            if (events.Count == 0) Add(heading, Loc.T("analyticsDetail.eventsNone"));
            else
            {
                Add(heading, events.Count.ToString());
                foreach (var e in events)
                    Add(e.Title, $"{EconomicCalendar.DisplayDate(e, Loc.IsGreek)} · {e.Country} · {e.Source}", e.Url);
            }
        }
        note.Text = Loc.T("analyticsDetail.riskNote");
    }

    private void UpdateRiskChart()
    {
        if(lines.SelectedIndices.Count==1&&riskRows.TryGetValue(lines.SelectedIndices[0],out var row))
            riskChart.SetData(row.Key,row.Label,row.Path,row.Events);
        else riskChart.SetData("","",Array.Empty<DrawdownObservation>(),Array.Empty<EconomicEvent>());
    }

    private void FillAllocation()
    {
        var holdings = host.Config.Portfolio.Select(p =>
        {
            var series = SeriesOf(p.StoreKey);
            // Historical valuation, not a purported current quote. Show the
            // actual date per holding; different currencies remain separate.
            var label=p.DisplayName(Loc.IsGreek)+(series.Count>0?" · "+series[^1].Day.ToString("yyyy-MM-dd"):"");
            decimal? value=null;
            if(series.Count>0)try{value=series[^1].Close*p.Quantity;}catch(OverflowException){}
            return (label,p.Currency,value);
        });
        var result = MarketMetrics.Allocation(holdings);
        foreach (var r in result.Rows) Add(r.Name, $"{r.Value:0.00} {r.Currency} · {r.PercentOfCurrency:0.0}% " + Loc.T("analyticsDetail.currency"));
        if (result.Unvalued > 0) Add(Loc.T("analyticsR5.noPrice"), result.Unvalued.ToString());
        foreach (var group in host.Config.PortfolioTransactions.GroupBy(t => (Key: (t.InstrumentKey ?? "").Trim().ToUpperInvariant(), Currency: (t.Currency ?? "").Trim().ToUpperInvariant())).Take(40))
        {
            var holding = host.Config.Portfolio.FirstOrDefault(p => string.Equals(p.Key, group.Key.Key, StringComparison.OrdinalIgnoreCase));
            var storeKey=holding?.StoreKey??QuoteHistoryKeys.FromLedgerKey(group.Key.Key)??"";
            var corporate=host.Config.CorporateReturnHistories.FirstOrDefault(h=>
                string.Equals(h.InstrumentKey,group.Key.Key,StringComparison.OrdinalIgnoreCase)&&
                string.Equals(h.Currency,group.Key.Currency,StringComparison.OrdinalIgnoreCase));
            var points=MarketMetrics.LedgerValuations(group,SeriesOf(storeKey),corporate);
            var twr=points is null?null:MarketMetrics.TimeWeightedReturnPercent(points);
            var detail=twr is { } v?$"{v:+0.00;-0.00;0.00}% · {points![0].Day:yyyy-MM-dd} – {points[^1].Day:yyyy-MM-dd}":
                Loc.T("analyticsDetail.twr");
            if(corporate is not null)detail+=" · "+corporate.Source;
            Add($"TWR · {group.Key.Key} · {group.Key.Currency}",detail);
        }
        note.Text = Loc.T("analyticsDetail.allocationNote");
    }

    private void FillNearMoves(IReadOnlyList<NewsItem> news)
    {
        var now=DateTimeOffset.UtcNow;
        foreach(var (inst,quote) in host.QuoteService.LastQuotes
            .Where(q=>NewsAnalytics.IsNearMoveObservation(q.Instrument,q.Quote,now)&&
                NewsAnalytics.MatchesMoveInstrument(q.Instrument,box.Value)).Take(20))
        {
            var near=NewsAnalytics.NearMoveForInstrument(news,inst,quote.AsOf);
            var observation=new MarketDisplayQuote(inst,quote,false);
            var time=quote.AsOf.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'");
            var foot=time+" · "+observation.Provider+(quote.Delayed?" · "+Loc.T("intelDetail.delayed"):"");
            var title=$"{inst.DisplayName(Loc.IsGreek)}  {quote.ChangePercent:+0.00;-0.00}%";
            var price=$"{quote.Price:0.####} {inst.Unit}";
            var count=Loc.T("analyticsDetail.near",near.Count);
            nearMoveRows.Add(lines.Items.Count);
            nearMoveKeys.Add(QuoteService.KeyOf(inst));
            tiles.Add(new VisualTile(title,price,count+" · "+foot,(double?)quote.ChangePercent));
            Add("▸ "+title,price+" · "+count+" · "+foot);
            foreach(var n in near)Add("     "+n.Title,$"{n.Source} · {n.PublishedAt.ToLocalTime():dd/MM HH:mm}",n.Url);
        }
        note.Text = Loc.T("analyticsDetail.movesNote");
    }

    internal static int NearMoveTileForRow(IReadOnlyList<int> headers,int row,int totalRows)
    {
        if(row<0||row>=totalRows)return -1;
        for(int i=headers.Count-1;i>=0;i--)
            if(headers[i]<=row)return i;
        return -1;
    }

    internal static int RestoreNearMoveRow(IReadOnlyList<string> keys,IReadOnlyList<int> headers,
        IReadOnlyList<string?> evidenceLinks,string? key,string? url)
    {
        if(key is null||keys.Count!=headers.Count)return -1;
        int tile=-1;
        for(int i=0;i<keys.Count;i++)if(string.Equals(keys[i],key,StringComparison.Ordinal)){tile=i;break;}
        if(tile<0)return -1;
        int first=headers[tile],end=tile+1<headers.Count?headers[tile+1]:evidenceLinks.Count;
        if(first<0||first>=end||end>evidenceLinks.Count)return -1;
        if(url is null)return first;
        var wanted=ReadLaterStore.ArticleKey(url);
        for(int row=first+1;row<end;row++)
            if(evidenceLinks[row] is {} candidate&&ReadLaterStore.ArticleKey(candidate)==wanted)return row;
        return -1;
    }

    private int TileEvidenceRow(int tile)=>drawing==View.NearMoves
        ?(tile>=0&&tile<nearMoveRows.Count?nearMoveRows[tile]:-1):tile;

    private int TileHeight => Math.Max(126 * DeviceDpi / 96, Font.Height * 7);
    private int TileColumns() => Math.Max(1, (canvas.ClientSize.Width - 16) / Math.Max(215 * DeviceDpi / 96, 1));
    private int TileRows() => (tiles.Count + TileColumns() - 1) / TileColumns();
    private Rectangle TileBounds(int index)
    {
        var columns = TileColumns();
        var width = Math.Max(1, (canvas.ClientSize.Width - 16) / columns);
        var col = index % columns;
        if (Loc.IsRtl) col = columns - 1 - col;
        return new Rectangle(8 + col * width, 8 + index / columns * TileHeight, Math.Max(1, width - 8), TileHeight - 8);
    }

    private void RefreshMarketPresentation()
    {
        if (IsDisposed || Disposing || !Visible || drawing is not (View.Heatmap or View.Risk or View.NearMoves)) return;
        if (InvokeRequired)
        {
            if (IsHandleCreated) try { BeginInvoke(new Action(RefreshMarketPresentation)); } catch (InvalidOperationException) { }
            return;
        }
        Reload();
    }

    private void PaintTiles(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (drawing == View.Entities) { PaintEntities(g); return; }
        if (drawing == View.Places) { PaintMap(g); return; }
        if (drawing == View.Relations) { PaintGraph(g); return; }
        if (drawing == View.Trend) { PaintTrend(g); return; }
        if (drawing == View.Indicators) { PaintIndicators(g); return; }
        if (drawing == View.Risk) return;
        g.TranslateTransform(0, canvas.AutoScrollPosition.Y);
        using var bold = new Font(Font, FontStyle.Bold);
        var hc = SystemInformation.HighContrast;
        var selected = lines.SelectedIndices.Count == 1 ? lines.SelectedIndices[0] : -1;
        if(drawing==View.NearMoves)selected=NearMoveTileForRow(nearMoveRows,selected,lines.Items.Count);
        for (var i = 0; i < tiles.Count; i++)
        {
            var r = TileBounds(i);
            if (r.Width < 30 || r.Height < 30) continue;
            var tile = tiles[i];
            var strength = tile.Value is { } v ? Math.Min(1.0, Math.Abs(v) / 5.0) : 0;
            var signal = tile.Value is null || tile.Value == 0 ? Theme.Border : tile.Value > 0 ? Color.SeaGreen : Color.Firebrick;
            var back = hc ? SystemColors.Window : tile.Value is null || tile.Value == 0
                ? Theme.Surface : Blend(Theme.Surface, signal, 0.13 + 0.43 * strength);
            using var brush = new SolidBrush(back);
            using var outline = new Pen(hc ? SystemColors.WindowText : i == selected ? Theme.Accent : Theme.Border, i == selected ? 2 : 1);
            using var stripe = new SolidBrush(hc ? SystemColors.WindowText : signal);
            g.FillRectangle(brush, r);
            g.DrawRectangle(outline, r.X, r.Y, r.Width - 1, r.Height - 1);
            g.FillRectangle(stripe, r.X + 1, r.Y + 1, 4, r.Height - 2);
            var text = hc ? SystemColors.WindowText : GalleryColorContrast.Readable(Theme.Text, back);
            var rtl = Loc.IsRtl ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left;
            var flags = rtl | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsTranslateTransform;
            int footerH = Math.Max(32, Font.Height * 2 + 5);
            int detailH = Math.Max(23, Font.Height + 7);
            TextRenderer.DrawText(g, tile.Title, bold, new Rectangle(r.X + 12, r.Y + 7, r.Width - 22,
                Math.Max(12, r.Height - footerH - detailH - 12)), text, flags | TextFormatFlags.WordBreak);
            TextRenderer.DrawText(g, tile.Detail, bold, new Rectangle(r.X + 12, r.Bottom - footerH - detailH, r.Width - 22, detailH),
                text, flags | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, tile.Foot, Font, new Rectangle(r.X + 12, r.Bottom - footerH, r.Width - 22, footerH - 4),
                text, flags | TextFormatFlags.WordBreak);
        }
    }

    private int EntityRowHeight=>Math.Max(58*DeviceDpi/96,Font.Height*3+12);
    internal static bool IsEntityRow(int index,int count)=>index>=0&&index<count;
    internal static int EntityIndexAt(Rectangle area,int rowHeight,int scrollY,int count,Point point)
    {
        if(rowHeight<=0||count<=0||!area.Contains(point)||point.X<area.Left+8||point.X>=area.Right-8)return -1;
        var y=point.Y-area.Top-8-scrollY;
        return y<0||!IsEntityRow(y/rowHeight,count)||y%rowHeight>=rowHeight-4?-1:y/rowHeight;
    }
    private void PaintEntities(Graphics g)
    {
        if(entities.Count==0)return;
        var selected=lines.SelectedIndices.Count==1?lines.SelectedIndices[0]:-1;
        var max=Math.Max(1,entities.Max(x=>x.Reports));
        var height=EntityRowHeight;
        var width=Math.Max(0,canvas.ClientSize.Width-16);
        if(width<60)return;
        var hc=SystemInformation.HighContrast;
        var ink=hc?SystemColors.WindowText:Theme.Text;
        var flags=TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|
            (Loc.IsRtl?TextFormatFlags.RightToLeft|TextFormatFlags.Right:TextFormatFlags.Left);
        using var accent=new SolidBrush(hc?SystemColors.Highlight:Theme.Accent);
        using var track=new SolidBrush(hc?SystemColors.Control:Theme.Border);
        using var outline=new Pen(hc?SystemColors.WindowText:Theme.Accent,2);
        for(int i=0;i<entities.Count;i++)
        {
            var row=new Rectangle(8,8+i*height+canvas.AutoScrollPosition.Y,width,height-4);
            if(row.Bottom<0||row.Top>=canvas.ClientSize.Height)continue;
            var entity=entities[i];
            if(i==selected)g.DrawRectangle(outline,row.X,row.Y,row.Width-1,row.Height-1);
            TextRenderer.DrawText(g,entity.Name,Font,new Rectangle(row.X+5,row.Y+3,row.Width-10,Font.Height+3),ink,flags);
            TextRenderer.DrawText(g,Loc.T("intelDetail.coverage",entity.Reports,entity.Publishers),Font,
                new Rectangle(row.X+5,row.Y+Font.Height+6,row.Width-10,Font.Height+3),ink,flags);
            var bar=new Rectangle(row.X+5,row.Bottom-10,row.Width-10,5);
            g.FillRectangle(track,bar);
            int length=(int)Math.Round(bar.Width*(double)entity.Reports/max);
            if(length>0)g.FillRectangle(accent,Loc.IsRtl?bar.Right-length:bar.X,bar.Y,length,bar.Height);
        }
        canvas.AccessibleDescription=selected>=0&&selected<entities.Count?
            entities[selected].Name+" · "+Loc.T("intelDetail.coverage",entities[selected].Reports,entities[selected].Publishers):
            Loc.T("analyticsDetail.names");
    }

    private Color Ink => SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Text;

    /// <summary>N11/N12: the continent outlines the weather pages already use, shaded by the number of publications that name a country there.</summary>
    internal static (Rectangle Map,int Columns,int RowHeight) GeographyLayout(Rectangle area,int fontHeight,int count)
    {
        int columns=Math.Clamp(area.Width/Math.Max(150,fontHeight*8),1,Math.Max(1,count));
        int rowHeight=fontHeight+9;
        int legendHeight=((count+columns-1)/columns)*rowHeight+8;
        return (new Rectangle(8,8,Math.Max(0,area.Width-16),Math.Max(0,area.Height-legendHeight-16)),columns,rowHeight);
    }

    private static Rectangle GeographyLegendCell(Rectangle map,int columns,int rowHeight,int index,bool rtl)
    {
        int col=index%columns;
        if(rtl)col=columns-1-col;
        int width=Math.Max(1,map.Width/columns);
        return new Rectangle(map.Left+col*width,map.Bottom+8+index/columns*rowHeight,width,rowHeight);
    }

    internal static int GeographyLegendIndexAt(Rectangle map,int columns,int rowHeight,int count,bool rtl,Point location)
    {
        if(map.Width<40||map.Height<30||columns<=0||rowHeight<=0)return -1;
        for(int i=0;i<count;i++)
            if(GeographyLegendCell(map,columns,rowHeight,i,rtl).Contains(location))return i;
        return -1;
    }

    private void PaintMap(Graphics g)
    {
        var area = canvas.ClientRectangle;
        if (area.Width < 80 || area.Height < 70) return;
        var hc = SystemInformation.HighContrast;
        var counts = places.GroupBy(p => p.ContinentKey)
            .ToDictionary(x => x.Key, x => x.Sum(p => p.Reports), StringComparer.OrdinalIgnoreCase);
        var most = Math.Max(1, counts.Values.DefaultIfEmpty(0).Max());
        var selected=lines.SelectedIndices.Count==1&&placeRows.TryGetValue(lines.SelectedIndices[0],out var keySelected)?keySelected:null;
        canvas.AccessibleDescription=selected is null?Loc.T("analyticsDetail.geographyNote"):
            Loc.T("continent."+selected)+" · "+counts.GetValueOrDefault(selected)+" · "+Loc.T("analyticsDetail.geographyNote");
        var continents = Continents.Order.ToArray();
        var (map,columns,rowHeight)=GeographyLayout(area,Font.Height,continents.Length);
        if (map.Width < 40 || map.Height < 30) return;
        var scale = Math.Min(map.Width / 360f, map.Height / 180f);
        var left = map.Left + (map.Width - 360 * scale) / 2;
        var top = map.Top + (map.Height - 180 * scale) / 2;
        PointF At(double lon, double lat) => new(left + (float)(lon + 180) * scale, top + (float)(90 - lat) * scale);
        using var grid = new Pen(hc ? SystemColors.GrayText : Color.FromArgb(95, Theme.Border)) { DashStyle = DashStyle.Dot };
        foreach (int lon in new[] {-120,-60,0,60,120}) g.DrawLine(grid, At(lon,-90), At(lon,90));
        foreach (int lat in new[] {-60,-30,0,30,60}) g.DrawLine(grid, At(-180,lat), At(180,lat));
        using var border = new Pen(hc ? SystemColors.WindowText : Theme.Border);
        for (int i = 0; i < continents.Length; i++)
        {
            var continent = continents[i];
            var key = Continents.Key(continent);
            counts.TryGetValue(key, out var n);
            var fill = hc ? SystemColors.Window : n == 0 ? Theme.Background : Blend(Theme.Background, Theme.Accent, 0.18 + 0.70 * n / most);
            using var brush = new SolidBrush(fill);
            bool active=string.Equals(key,selected,StringComparison.OrdinalIgnoreCase);
            using var emphasis=new Pen(hc?SystemColors.Highlight:GalleryColorContrast.Readable(Theme.Accent,Theme.Background),2.5f);
            foreach (var outline in Continents.Outline(continent))
            {
                var points = outline.Select(p => At(p.Lon,p.Lat)).ToArray();
                if (points.Length < 3) continue;
                g.FillPolygon(brush, points);
                g.DrawPolygon(active?emphasis:border, points);
            }
            var cell=GeographyLegendCell(map,columns,rowHeight,i,Loc.IsRtl);
            if(active)g.DrawRectangle(emphasis,Rectangle.Inflate(cell,-1,-1));
            using var swatch = new SolidBrush(hc ? SystemColors.WindowText : fill);
            var sample = new Rectangle(cell.Left+2,cell.Top+3,12,Math.Max(8,rowHeight-8));
            g.FillRectangle(swatch,sample);g.DrawRectangle(border,sample);
            TextRenderer.DrawText(g,Loc.T("continent."+key)+" · "+n,Font,
                new Rectangle(cell.Left+20,cell.Top,Math.Max(1,cell.Width-24),cell.Height),Ink,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
    }

    internal static string[] RelationNames(IReadOnlyList<EntityLink> links,int capacity,int selectedIndex)
    {
        if(capacity<=0)return Array.Empty<string>();
        var ranked=links.SelectMany(r=>new[]{r.A,r.B}).GroupBy(n=>n,StringComparer.Ordinal)
            .OrderByDescending(group=>links.Where(r=>r.A==group.Key||r.B==group.Key).Sum(r=>r.Reports))
            .ThenBy(group=>group.Key,StringComparer.CurrentCulture).Select(group=>group.Key);
        var selected=selectedIndex>=0&&selectedIndex<links.Count
            ?new[]{links[selectedIndex].A,links[selectedIndex].B}:Array.Empty<string>();
        return selected.Concat(ranked).Distinct(StringComparer.Ordinal).Take(capacity).ToArray();
    }

    internal static int EntityEvidenceRow(IReadOnlyList<NewsEntity> rows,string? name)
    {
        if(string.IsNullOrEmpty(name))return -1;
        for(int i=0;i<rows.Count;i++)
            if(string.Equals(rows[i].Name,name,StringComparison.OrdinalIgnoreCase))return i;
        return -1;
    }

    internal static int RelationEvidenceRow(IReadOnlyList<EntityLink> rows,EntityLink? previous)
    {
        if(previous is null)return -1;
        bool Same(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
        for(int i=0;i<rows.Count;i++)
            if((Same(rows[i].A,previous.A)&&Same(rows[i].B,previous.B))||
               (Same(rows[i].A,previous.B)&&Same(rows[i].B,previous.A)))return i;
        return -1;
    }

    // One geometry owner for painting and pointer admission, including RTL.
    internal static Dictionary<string,(Rectangle Label,Point Anchor)> RelationLayout(
        IReadOnlyList<EntityLink> rows,Rectangle area,int rowHeight,int labelWidth,int selectedIndex,bool rtl)
    {
        var at=new Dictionary<string,(Rectangle Label,Point Anchor)>(StringComparer.Ordinal);
        if(area.Width<160||area.Height<30||rowHeight<5||labelWidth<1||labelWidth>area.Width/3)return at;
        int perSide=Math.Clamp(area.Height/rowHeight,1,7);
        var names=RelationNames(rows,perSide*2,selectedIndex);
        int leftCount=(names.Length+1)/2;
        if(IsEntityRow(selectedIndex,rows.Count)&&names.Length>1)
            (names[1],names[leftCount])=(names[leftCount],names[1]);
        for(int i=0;i<names.Length;i++)
        {
            bool first=i<leftCount;
            bool left=first!=rtl;
            int index=first?i:i-leftCount;
            int count=first?leftCount:names.Length-leftCount;
            int y=area.Top+(int)((index+0.5)*area.Height/Math.Max(1,count))-rowHeight/2;
            var bounds=new Rectangle(left?area.Left:area.Right-labelWidth,y,labelWidth,rowHeight-4);
            at[names[i]]=(bounds,new Point(left?bounds.Right:bounds.Left,bounds.Top+bounds.Height/2));
        }
        return at;
    }

    private (Rectangle Area,Dictionary<string,(Rectangle Label,Point Anchor)> Nodes) CurrentRelationLayout(int selectedIndex)
    {
        var area=Rectangle.Inflate(canvas.ClientRectangle,-10,-10);
        if(IsEntityRow(selectedIndex,relations.Count))
        {
            int header=Font.Height+8;
            area=new Rectangle(area.X,area.Y+header,area.Width,Math.Max(0,area.Height-header));
        }
        int rowHeight=Math.Max(Font.Height+9,26*DeviceDpi/96);
        int labelWidth=Math.Min(area.Width/3,Math.Max(90,180*DeviceDpi/96));
        return (area,RelationLayout(relations,area,rowHeight,labelWidth,selectedIndex,Loc.IsRtl));
    }

    internal static int RelationIndexAt(IReadOnlyList<EntityLink> rows,
        IReadOnlyDictionary<string,(Rectangle Label,Point Anchor)> nodes,Rectangle area,Point location,int selectedIndex,int tolerance)
    {
        if(!area.Contains(location))return -1;
        var hits=new List<int>();
        // A label can select a unique visible connection, but must never
        // silently choose one of several different evidence relationships.
        string? label=nodes.Where(n=>n.Value.Label.Contains(location)).Select(n=>n.Key).FirstOrDefault();
        int mid=area.Left+area.Width/2;
        using var hitPen=new Pen(Color.Black,Math.Max(1,tolerance)*2f);
        for(int i=0;i<rows.Count;i++)
        {
            var row=rows[i];
            if(!nodes.TryGetValue(row.A,out var a)||!nodes.TryGetValue(row.B,out var b))continue;
            if(label is not null)
            {
                if(row.A==label||row.B==label)hits.Add(i);
                continue;
            }
            using var curve=new GraphicsPath();
            curve.AddBezier(a.Anchor,new Point(mid,a.Anchor.Y),new Point(mid,b.Anchor.Y),b.Anchor);
            if(curve.IsOutlineVisible(location,hitPen))hits.Add(i);
        }
        return hits.Count==1?hits[0]:hits.Contains(selectedIndex)?selectedIndex:-1;
    }

    /// <summary>N13: co-occurrence graph of names from observed headlines; pointer and keyboard list share evidence selection.</summary>
    private void PaintGraph(Graphics g)
    {
        var full=Rectangle.Inflate(canvas.ClientRectangle,-10,-10);
        if(full.Width<160||full.Height<45)return;
        int selectedIndex=lines.SelectedIndices.Count==1?lines.SelectedIndices[0]:-1;
        EntityLink? selected=IsEntityRow(selectedIndex,relations.Count)?relations[selectedIndex]:null;
        var flags=TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|
            (Loc.IsRtl?TextFormatFlags.RightToLeft|TextFormatFlags.Right:TextFormatFlags.Left);
        if(selected is not null)
        {
            var heading=$"{selected.A} ↔ {selected.B} · "+Loc.T("analyticsDetail.shared",selected.Reports);
            canvas.AccessibleDescription=heading;
            TextRenderer.DrawText(g,heading,Font,new Rectangle(full.X,full.Y,full.Width,Font.Height+4),Ink,flags);
        }
        else canvas.AccessibleDescription=Loc.T("analyticsR5.relations");
        var layout=CurrentRelationLayout(selectedIndex);
        var area=layout.Area;
        var at=layout.Nodes;
        if(at.Count==0)return;
        var hc=SystemInformation.HighContrast;
        foreach(var link in relations.OrderBy(r=>ReferenceEquals(r,selected)?1:0).ThenBy(r=>r.Reports))
        {
            if(!at.TryGetValue(link.A,out var a)||!at.TryGetValue(link.B,out var b))continue;
            bool active=ReferenceEquals(link,selected);
            var color=hc?(active?SystemColors.Highlight:SystemColors.WindowText):
                active?GalleryColorContrast.Readable(Theme.Accent,Theme.Surface):Color.FromArgb(selected is null?145:75,Theme.Accent);
            using var pen=new Pen(color,Math.Min(7,(active?3:1)+link.Reports/2f));
            var mid=area.Left+area.Width/2;
            g.DrawBezier(pen,a.Anchor,new Point(mid,a.Anchor.Y),new Point(mid,b.Anchor.Y),b.Anchor);
        }
        using var fill=new SolidBrush(hc?SystemColors.Window:Theme.Surface);
        using var border=new Pen(hc?SystemColors.WindowText:Theme.Border);
        foreach(var (name,node) in at)
        {
            bool active=selected is not null&&(name==selected.A||name==selected.B);
            g.FillRectangle(fill,node.Label);
            using var activeBorder=new Pen(hc?SystemColors.Highlight:GalleryColorContrast.Readable(Theme.Accent,Theme.Surface),2);
            g.DrawRectangle(active?activeBorder:border,node.Label);
            TextRenderer.DrawText(g,name,Font,Rectangle.Inflate(node.Label,-5,-2),Ink,
                TextFormatFlags.VerticalCenter|flags);
        }
    }

    private Rectangle TrendPlot()
    {
        var area=canvas.ClientRectangle;
        int top=Font.Height+12,bottom=Font.Height*2+10;
        int left=Math.Max(45,Font.Height*3);
        return new Rectangle(Loc.IsRtl?15:left,top,Math.Max(0,area.Width-left-15),Math.Max(0,area.Height-top-bottom));
    }

    internal static int TrendIndexAt(Rectangle plot,Point location,int count,bool rtl=false)
    {
        if(count<=0||plot.Width<40||plot.Height<25||!plot.Contains(location))return -1;
        int offset=rtl?plot.Right-1-location.X:location.X-plot.Left;
        return Math.Min(count-1,(int)((long)offset*count/plot.Width));
    }

    internal static float TrendBucketLeft(Rectangle plot,int index,int count,bool rtl)
        =>plot.Left+(rtl?count-1-index:index)*(plot.Width/(float)count);

    /// <summary>N14: headlines and distinct publishers per actual time bucket; synchronized evidence selection.</summary>
    private void PaintTrend(Graphics g)
    {
        if(trend.Count==0)return;
        var area=canvas.ClientRectangle;
        int top=Font.Height+12,bottom=Font.Height*2+10;
        var plot=TrendPlot();
        if(plot.Width<40||plot.Height<25)return;
        int most=Math.Max(1,trend.Max(t=>Math.Max(t.Reports,t.Publishers)));
        var hc=SystemInformation.HighContrast;
        using var grid=new Pen(hc?SystemColors.GrayText:Theme.Border){DashStyle=DashStyle.Dot};
        using var reports=new SolidBrush(hc?SystemColors.WindowText:Theme.Accent);
        using var publisher=new Pen(hc?SystemColors.WindowText:Theme.Text,2f){DashStyle=DashStyle.Dash};
        using var dots=new SolidBrush(hc?SystemColors.WindowText:Theme.Text);
        for(int i=0;i<=4;i++)
        {
            int value=(int)Math.Round(most*i/4d);
            float y=plot.Bottom-(float)value/most*plot.Height;
            g.DrawLine(grid,plot.Left,y,plot.Right,y);
            var axis=Loc.IsRtl?new Rectangle(plot.Right+4,(int)y-Font.Height/2,Math.Max(1,area.Width-plot.Right-4),Font.Height):
                new Rectangle(0,(int)y-Font.Height/2,plot.Left-4,Font.Height);
            TextRenderer.DrawText(g,value.ToString(),Font,axis,Ink,
                (Loc.IsRtl?TextFormatFlags.Left:TextFormatFlags.Right)|TextFormatFlags.VerticalCenter);
        }
        float step=plot.Width/(float)trend.Count;
        var selected=lines.SelectedIndices.Count==1?lines.SelectedIndices[0]:-1;
        if(selected>=0&&selected<trend.Count)
        {
            var band=new RectangleF(TrendBucketLeft(plot,selected,trend.Count,Loc.IsRtl),plot.Top,step,plot.Height);
            using var shade=new SolidBrush(hc?SystemColors.Window:Blend(Theme.Surface,Theme.Accent,0.12));
            using var outline=new Pen(hc?SystemColors.Highlight:GalleryColorContrast.Readable(Theme.Accent,Theme.Surface),1.5f);
            g.FillRectangle(shade,band);
            g.DrawRectangle(outline,band.X,band.Y,Math.Max(1,band.Width-1),band.Height);
        }
        var nodes=new List<PointF>();
        int labelEvery=Math.Max(1,(int)Math.Ceiling((Font.Height*5)/step));
        for(int i=0;i<trend.Count;i++)
        {
            float x=TrendBucketLeft(plot,i,trend.Count,Loc.IsRtl)+step/2;
            float height=plot.Height*trend[i].Reports/(float)most;
            float width=Math.Max(2,step*0.62f);
            if(height>0)g.FillRectangle(reports,x-width/2,plot.Bottom-height,width,height);
            nodes.Add(new PointF(x,plot.Bottom-plot.Height*trend[i].Publishers/(float)most));
            if(i%labelEvery==0)
            {
                var time=trend[i].Start.ToLocalTime();
                TextRenderer.DrawText(g,time.ToString("dd/MM")+"\n"+time.ToString("HH:mm"),Font,
                    new Rectangle((int)x-Font.Height*3,plot.Bottom+3,Font.Height*6,bottom-3),Ink,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
            }
        }
        if(nodes.Count>1)g.DrawLines(publisher,nodes.ToArray());
        foreach(var p in nodes)g.FillEllipse(dots,p.X-3,p.Y-3,6,6);
        var heading=selected>=0&&selected<trend.Count
            ?trend[selected].Start.ToLocalTime().ToString("dd/MM HH:mm")+" · "+
                Loc.T("intelDetail.reports",trend[selected].Reports,trend[selected].Publishers,"")
            :Loc.T("analyticsDetail.termCounts");
        canvas.AccessibleDescription=heading;
        TextRenderer.DrawText(g,heading,Font,new Rectangle(8,1,area.Width-16,top-2),Ink,
            TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
    }

    private static string IndicatorName(string id) => id switch
    {
        EconomicCalendar.BlsCpiSeries => Loc.T("analyticsDetail.cpi"),
        EconomicCalendar.BlsUnemploymentSeries => Loc.T("analyticsDetail.jobs"),
        EconomicCalendar.EurostatInflationSeries => Loc.T("analyticsDetail.hicp"),
        EconomicCalendar.EurostatUnemploymentSeries => Loc.T("analyticsDetail.euJobs"),
        _ => id
    };

    private static string IndicatorUnit(EconomicObservation observation) => observation.Unit == "%" ? "%" :
        Loc.T("analyticsDetail.index");

    private Rectangle IndicatorPlot()
    {
        int Px(float n)=>(int)Math.Ceiling(n*DeviceDpi/96f);
        return new Rectangle(Px(70),Px(30),Math.Max(0,canvas.ClientSize.Width-Px(90)),
            Math.Max(0,canvas.ClientSize.Height-Px(62)));
    }

    private static int MonthOffset(DateOnly first,DateOnly month)=>(month.Year-first.Year)*12+month.Month-first.Month;

    internal static int IndicatorEvidenceRow(IReadOnlyList<EconomicObservation> rows,string seriesId,DateOnly month)
    {
        for(int i=0;i<rows.Count;i++)
            if(rows[i].SeriesId==seriesId&&rows[i].Month==month)return rows.Count-1-i;
        return -1;
    }

    internal static int IndicatorIndexAt(Rectangle plot,Point location,IReadOnlyList<EconomicObservation> rows)
    {
        if(rows.Count==0||plot.Width<30||plot.Height<20||location.X<plot.Left||location.X>plot.Right||
            location.Y<plot.Top||location.Y>plot.Bottom)return -1;
        var first=rows[0].Month;
        double month=(location.X-plot.Left)/(double)plot.Width*Math.Max(1,MonthOffset(first,rows[^1].Month));
        int best=0;
        for(int i=1;i<rows.Count;i++)
            if(Math.Abs(MonthOffset(first,rows[i].Month)-month)<Math.Abs(MonthOffset(first,rows[best].Month)-month))best=i;
        return best;
    }

    private void PaintIndicators(Graphics g)
    {
        var rows = indicatorChart;
        var area = canvas.ClientRectangle;
        if (rows.Count == 0)
        {
            TextRenderer.DrawText(g, Loc.T("analyticsDetail.fetchPrompt"),
                Font, area, Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        var scale = DeviceDpi / 96f;
        int Px(float n) => (int)Math.Ceiling(n * scale);
        var plot = IndicatorPlot();
        if (plot.Width < 30 || plot.Height < 20) return;
        var min = (double)rows.Min(o => o.Value);
        var max = (double)rows.Max(o => o.Value);
        if (max == min) { var pad = Math.Max(0.1, Math.Abs(min) * 0.01); min -= pad; max += pad; }
        var first = rows[0].Month;
        int Offset(DateOnly month) => MonthOffset(first,month);
        var span = Math.Max(1, Offset(rows[^1].Month));
        PointF Point(EconomicObservation o) => new(plot.Left + (float)(Offset(o.Month) / (double)span * plot.Width),
            plot.Bottom - (float)(((double)o.Value - min) / (max - min) * plot.Height));
        using var grid = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Border);
        using var pen = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Accent, Math.Max(1.5f, 2 * scale));
        using var dot = new SolidBrush(pen.Color);
        int selected=lines.SelectedIndices.Count==1?rows.Count-1-lines.SelectedIndices[0]:-1;
        var heading=IndicatorName(rows[0].SeriesId)+" · "+IndicatorUnit(rows[0]);
        if(selected>=0&&selected<rows.Count)
        {
            var o=rows[selected];
            heading+=" · "+o.Month.ToString("yyyy-MM",System.Globalization.CultureInfo.InvariantCulture)+" · "+o.Value.ToString("0.####");
        }
        canvas.AccessibleDescription=heading;
        TextRenderer.DrawText(g,heading, Font,
            new Rectangle(Px(8), Px(4), area.Width - Px(16), Px(22)), Ink, TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        for (int i = 0; i <= 2; i++)
        {
            var y = plot.Bottom - plot.Height * i / 2;
            g.DrawLine(grid, plot.Left, y, plot.Right, y);
            TextRenderer.DrawText(g, (min + (max - min) * i / 2).ToString("0.##"), Font,
                new Rectangle(0, y - Font.Height / 2, plot.Left - Px(5), Font.Height), Ink, TextFormatFlags.Right);
        }
        for (int i = 0; i < rows.Count; i++)
        {
            var p = Point(rows[i]);
            if (i > 0 && EconomicCalendar.AdjacentObservationMonths(rows[i-1].Month, rows[i].Month))
                g.DrawLine(pen, Point(rows[i-1]), p);
            var radius = Math.Max(2, Px(2));
            g.FillEllipse(dot, p.X - radius, p.Y - radius, radius * 2, radius * 2);
        }
        if(selected>=0&&selected<rows.Count)
        {
            var p=Point(rows[selected]);
            using var highlight=new Pen(Ink,Math.Max(1.5f,scale*1.5f));
            g.DrawLine(highlight,p.X,plot.Top,p.X,plot.Bottom);
            g.DrawEllipse(highlight,p.X-Px(5),p.Y-Px(5),Px(10),Px(10));
        }
        TextRenderer.DrawText(g, first.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture), Font,
            new Point(plot.Left, plot.Bottom + Px(5)), Ink);
        if (rows.Count > 1)
            TextRenderer.DrawText(g, rows[^1].Month.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture), Font,
                new Rectangle(plot.Left, plot.Bottom + Px(5), plot.Width, Font.Height + Px(3)), Ink, TextFormatFlags.Right);
    }

    /// <summary>Keep both evidence columns visible in narrow windows.</summary>
    private void FitColumns()
    {
        if (manualColumnWidths || fittingColumns || lines.Columns.Count != 2 || lines.ClientSize.Width <= 0) return;
        var (name, detail) = ColumnWidths(Math.Max(0, lines.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4));
        fittingColumns = true;
        try { lines.Columns[0].Width = name; lines.Columns[1].Width = detail; }
        finally { fittingColumns = false; }
    }

    private static Color Blend(Color a, Color b, double t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!IsHandleCreated) return;
        if (drawing is View.Heatmap or View.Mosaic or View.NearMoves) canvas.AutoScrollMinSize = new Size(0, TileRows() * TileHeight + 12);
        else if (canvas.Visible)
        {
            lines.Height = Math.Max(140, ClientSize.Height * 2 / 5);
            if(drawing==View.Entities)canvas.AutoScrollMinSize=new Size(0,entities.Count*EntityRowHeight+16);
        }
        canvas.Invalidate();
        FitColumns();
    }

    private static bool IsEurostatObservation(EconomicObservation o) =>
        o.SeriesId is EconomicCalendar.EurostatInflationSeries or EconomicCalendar.EurostatUnemploymentSeries;

    private void UpdateIndicatorButtons()
    {
        loadIndicators.Enabled = indicatorRequest is null && !blsIndicatorsBlocked;
        loadEurostatIndicators.Enabled = indicatorRequest is null && !eurostatIndicatorsBlocked;
    }

    private async Task LoadIndicatorsAsync(bool eurostat)
    {
        if (indicatorRequest is not null || IsDisposed || Disposing || !Visible || views.SelectedIndex != (int)View.Indicators ||
            (eurostat ? eurostatIndicatorsBlocked : blsIndicatorsBlocked)) return;
        using var request = new CancellationTokenSource();
        indicatorRequest = request;
        UpdateIndicatorButtons();
        var provider = eurostat ? "Eurostat" : "BLS";
        note.Text = Loc.T("analyticsDetail.fetching", provider);
        try
        {
            var result = eurostat ? await EconomicCalendar.FetchEurostatObservationsAsync(request.Token)
                : await EconomicCalendar.FetchBlsObservationsAsync(request.Token);
            if (request.IsCancellationRequested || IsDisposed || Disposing || !Visible || views.SelectedIndex != (int)View.Indicators) return;
            // An empty response cannot establish fresh observations. Keep the
            // previously admitted evidence and its original retrieval timestamp.
            if(!result.Any())
            {
                note.Text=Loc.T("analyticsDetail.fetchFailed");
                return;
            }
            observations = observations.Where(o => IsEurostatObservation(o) != eurostat).Concat(result)
                .OrderBy(o => o.SeriesId, StringComparer.Ordinal).ThenByDescending(o => o.Month).ToArray();
            if (eurostat) eurostatFetchedAt = DateTimeOffset.Now;
            else observationFetchedAt = DateTimeOffset.Now;
            if ((indicatorSeries.SelectedIndex >= 2) != eurostat)
                indicatorSeries.SelectedIndex = eurostat ? 2 : 0;
            Reload();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (HttpRequestException ex) when (EconomicCalendar.IsAccessRefused(ex.StatusCode))
        {
            if (eurostat) eurostatIndicatorsBlocked = true;
            else blsIndicatorsBlocked = true;
            if (!IsDisposed && !Disposing && Visible && views.SelectedIndex == (int)View.Indicators)
                note.Text = Loc.T("econR5.refused", provider);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or System.Text.Json.JsonException or OperationCanceledException)
        {
            if (!request.IsCancellationRequested && !IsDisposed && !Disposing && Visible && views.SelectedIndex == (int)View.Indicators)
                note.Text = Loc.T("analyticsDetail.fetchFailed");
        }
        finally
        {
            indicatorRequest = null;
            if (!IsDisposed && !Disposing) UpdateIndicatorButtons();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { evidenceMenu.Dispose(); indicatorRequest?.Cancel(); Theme.Changed -= ApplyLook; host.QuotesUpdated -= RefreshMarketPresentation; }
        base.Dispose(disposing);
    }

    private void SaveSelectedEntity()
    {
        if(drawing!=View.Entities||lines.SelectedIndices.Count!=1||
            !IsEntityRow(lines.SelectedIndices[0],entities.Count))return;
        var name=entities[lines.SelectedIndices[0]].Name;
        if(MessageBox.Show(this,name+"\n\n"+Loc.T("settingsR5.topicNote"),Loc.T("settingsR5.addTopic"),
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        var outcome=host.AddEntityTopic(name);
        note.Text=Loc.T(outcome switch
        {
            TopicWatch.EntityAddResult.Added=>"settingsR5.topicAdded",
            TopicWatch.EntityAddResult.AlreadyCovered=>"msg.alreadySaved",
            TopicWatch.EntityAddResult.InvalidName=>"settingsR5.nameLimit",
            TopicWatch.EntityAddResult.LimitReached=>"settingsR5.topicLimit",
            _=>"analyticsR5.savedFailed"
        });
    }

    internal static IReadOnlyList<string> AdmittedEvidenceLinks(IEnumerable<string?> candidates)
        =>candidates.Where(NetGuard.IsPublicHttpUrl).Select(u=>u!)
            .DistinctBy(ReadLaterStore.ArticleKey,StringComparer.Ordinal).Take(10).ToArray();

    private IReadOnlyList<string> SelectedEvidenceLinks()
    {
        int index=lines.SelectedIndices.Count==1?lines.SelectedIndices[0]:-1;
        if(index<0||index>=links.Count)return Array.Empty<string>();
        IEnumerable<string?> candidates=drawing switch
        {
            View.Entities when index<entities.Count=>entities[index].Links,
            View.Relations when index<relations.Count=>relations[index].Links,
            View.Trend when index<trend.Count=>trend[index].Links,
            _=>new[]{links[index]}
        };
        return AdmittedEvidenceLinks(candidates);
    }

    private static void OpenEvidenceLink(string url)
    {
        if(!NetGuard.IsPublicHttpUrl(url))return;
        try { Process.Start(new ProcessStartInfo(url){UseShellExecute=true}); }
        catch(Exception ex) when(ex is InvalidOperationException or Win32Exception) { }
    }

    private void OpenSelected()
    {
        var selected=SelectedEvidenceLinks();
        if(selected.Count==0)return;
        if(selected.Count==1){OpenEvidenceLink(selected[0]);return;}
        evidenceMenu.Close();
        while(evidenceMenu.Items.Count>0)evidenceMenu.Items[0].Dispose();
        foreach(var url in selected)
        {
            var uri=new Uri(url);
            string label=uri.Host+uri.PathAndQuery;
            if(label.Length>105)label=label[..102]+"…";
            var item=new ToolStripMenuItem(label.Replace("&","&&")){ToolTipText=url,AccessibleName=url};
            item.Click+=(_,_)=>OpenEvidenceLink(url);
            evidenceMenu.Items.Add(item);
        }
        // Open from the selected list row or the accessible toolbar action.
        evidenceMenu.Show(openEvidence,new Point(0,openEvidence.Height));
    }
}
