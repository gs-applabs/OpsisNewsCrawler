using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Plugin.Abstractions;
using System.ComponentModel;
using System.Diagnostics;

namespace OpsisNewsCrawler.Windows;

/// <summary>Opsis-themed P2 research center; reads cached news and snapshots without polling sources.</summary>
public sealed class P2InsightsForm : Form
{
    private readonly TickerHost host;
    private readonly FlatComboBox views = new() { Width=300 };
    private readonly FlatButton export = new();
    private readonly FlatButton exportWeekly = new();
    private readonly FlatComboBox digestScope = new() { Width=250 };
    private readonly DateTimePicker digestDate = new() { Format=DateTimePickerFormat.Short, Width=125 };
    private readonly FlatButton importCalendar = new();
    private readonly FlatButton onlineCalendar = new();
    private readonly FlatButton eurostatCalendar = new();
    private readonly FlatButton corporateCalendar = new();
    private readonly FlatButton officialAnnouncements = new();
    private DateOnly? cachedDividendDay;
    private DateTimeOffset cachedDividendAt;
    private IReadOnlyList<EconomicEvent> cachedDividends = Array.Empty<EconomicEvent>();
    private static readonly CorporateRequestBudget dividendBudget = new(TimeSpan.FromMinutes(1));
    private bool DividendUnavailable => dividendBlocked || dividendBudget.IsRefused;
    private bool dividendBlocked;
    private DateOnly? autoDividendBase;
    private int autoDividendOffset;
    private CancellationTokenSource? calendarDownload;
    private readonly FlatComboBox calendarAuto = new() { Width=230 };
    private System.Windows.Forms.Timer? calendarTimer;
    private bool autoRefreshRunning;
    private bool blsScheduleBlocked, eurostatScheduleBlocked;
    private readonly FlatComboBox calendarRange = new() { Width=180 };
    private readonly FlatComboBox calendarImpact = new() { Width=180 };
    private readonly FlatComboBox calendarCountry = new() { Width=180 };
    private readonly FlatComboBox calendarCategory = new() { Width=190 };
    private readonly FlatButton backupCalendar = new();
    private readonly FlowLayoutPanel bar = new() { Dock=DockStyle.Top, Height=195, FlowDirection=FlowDirection.LeftToRight,
        WrapContents=true, AutoScroll=true, Padding=new Padding(10,8,8,0) };
    private readonly FlatButton relatedCalendarNews = new();
    private readonly List<EconomicEvent> displayedEvents = new();
    private readonly List<string> calendarCountries = new() { "" };
    private bool updatingCountries;
    private readonly FlatButton exportCalendar = new();
    private readonly FlatButton evidence = new();
    private readonly FlatButton mergeStories = new();
    private readonly FlatButton resetStories = new();
    private readonly FlatButton newTransaction = new();
    private readonly FlatButton openPortfolio = new();
    private readonly FlatButton openAnalysis = new();
    private readonly FlatButton mediaPlaylist = new();
    private readonly FlatButton refresh = new();
    private readonly FlatComboBox clusterFilter = new() { Width=250 };
    private readonly FlatComboBox activityKind = new() { Width=180 }, activityRange = new() { Width=180 };
    private readonly FlatButton exportActivity = new();
    private IReadOnlyList<TimelineLine> displayedActivity = Array.Empty<TimelineLine>();
    private static readonly string[] ActivityKinds = { "", "News", "Breaking", "Market", "Weather", "Hazard", "Calendar" };
    private readonly List<StoryCluster> displayedClusters = new();
    private readonly FlatText searchBox = new() { Width=220 };
    private readonly FlatButton storyTimeline = new();
    private readonly FlatButton focusReader = new();
    private readonly FlatButton analyticsButton = new();
    private readonly FlatComboBox topicChoice = new() { Width=220 };
    private bool updatingTopics;
    private readonly Label summary = new() { Dock=DockStyle.Bottom, Height=34, AutoEllipsis=true };
    private readonly TextBox details = new() { Dock=DockStyle.Bottom, Height=76, Multiline=true, ReadOnly=true,
        ScrollBars=ScrollBars.Vertical, WordWrap=true, Visible=false, BorderStyle=BorderStyle.FixedSingle };
    private int displayedView = -1;
    private bool rebuildingRows, fittingColumns, manualColumnWidths;
    private readonly ListView lines = new()
    {
        Dock=DockStyle.Fill, View=View.Details, FullRowSelect=true,
        GridLines=false, HideSelection=false, MultiSelect=false
    };
    private readonly List<(string Name, string Detail, string? Url)> visible = new();

    public P2InsightsForm(TickerHost host)
    {
        this.host=host;
        Text=Loc.T("app.name") + " — " + Loc.T("intelR5.title");
        StartPosition=FormStartPosition.CenterParent;
        Size=new Size(1060,680);
        MinimumSize=new Size(720,460);
        Font=new Font("Segoe UI",9.5f);
        AutoScaleMode=AutoScaleMode.Dpi;
        RightToLeft=Loc.IsRtl?RightToLeft.Yes:RightToLeft.No;
        RightToLeftLayout=Loc.IsRtl;
        lines.RightToLeftLayout=Loc.IsRtl;
        lines.Columns.Add(Loc.T("intelR5.event"),690);
        lines.Columns.Add(Loc.T("intelR5.source"),290);
        lines.AccessibleRole=AccessibleRole.List;
        lines.AccessibleName=Loc.T("intelR5.feed");
        // Navigation stays first; the scrollable toolbar keeps every action reachable at minimum size.
        bar.Controls.Add(views);
        views.SetItems(new[]{Loc.T("intelR5.timeline"),Loc.T("intelR5.clusters"),Loc.T("settingsR5.topics"),Loc.T("intelR5.trades"),Loc.T("intelR5.calendar")},0);
        views.SelectedIndexChanged+=(_,_)=>{if(views.SelectedIndex!=4)calendarDownload?.Cancel();ConfigureCalendarTimer();Reload();};
        clusterFilter.SetItems(new[]{Loc.T("intelR5.allClusters"),Loc.T("intelR5.multiGroups"),Loc.T("intelR5.oneGroup")},0);
        clusterFilter.Visible=false;
        clusterFilter.SelectedIndexChanged+=(_,_)=>Reload();
        refresh.Text=Loc.T("intelR5.refresh");
        refresh.Click+=(_,_)=>Reload();
        export.Text=Loc.T("intelR5.dailyHtml");
        export.Click+=(_,_)=>ExportDigest();
        exportWeekly.Text=Loc.T("intelR5.weeklyHtml");
        exportWeekly.Click+=(_,_)=>ExportWeeklyDigest();
        digestScope.SetItems(new[]{Loc.T("intelR5.allNews"),Loc.T("intelR5.watchedNews")},0);
        digestScope.AccessibleName=Loc.T("intelR5.digestScope");
        digestDate.AccessibleName=Loc.T("intelR5.endingDate");
        digestDate.MinDate=DateTime.Today.AddYears(-5);
        digestDate.MaxDate=DateTime.Today;
        digestDate.Value=DateTime.Today;
        importCalendar.Text=Loc.T("intelR5.importCalendar");
        importCalendar.Click+=(_,_)=>ImportCalendar();
        onlineCalendar.Text=Loc.T("econR5.updateBls");
        onlineCalendar.Click+=async (_,_)=>await UpdateOnlineCalendarAsync(false);
        eurostatCalendar.Text=Loc.T("econR5.updateEuro");
        eurostatCalendar.Click+=async (_,_)=>await UpdateOnlineCalendarAsync(true);
        corporateCalendar.Text=Loc.T("econR5.freeDiv");
        corporateCalendar.Click+=async (_,_)=>await UpdateCorporateCalendarAsync();
        officialAnnouncements.Text=Loc.T("econR5.athens");
        officialAnnouncements.Click+=(_,_)=>OpenOfficialAnnouncements();
        eurostatCalendar.Visible=false;
        onlineCalendar.Visible=false;
        calendarAuto.SetItems(new[]{Loc.T("econR5.autoOff"),Loc.T("econR5.hourly", "BLS"),Loc.T("econR5.hourly", "Eurostat"),Loc.T("econR5.hourlyBoth"),Loc.T("econR5.hourlyDiv"),Loc.T("econR5.hourlyAll")},0);
        calendarAuto.AccessibleName=Loc.T("econR5.autoLabel");
        calendarAuto.SelectedIndexChanged+=(_,_)=>{calendarDownload?.Cancel();ConfigureCalendarTimer();};
        VisibleChanged+=(_,_)=>{if(!Visible)calendarDownload?.Cancel();else UpdateCalendarButtons();ConfigureCalendarTimer();};
        calendarRange.SetItems(new[]{Loc.T("econR5.nextDays", 7),Loc.T("econR5.nextDays", 30),Loc.T("econR5.nextDays", 90),Loc.T("econR5.previousDays", 30)},2);
        calendarImpact.SetItems(new[]{Loc.T("econR5.allImpact"),Loc.T("econR5.level", "1+"),Loc.T("econR5.level", "2+"),Loc.T("econR5.level", 3)},0);
        calendarCategory.SetItems(new[]{Loc.T("calendar.category.all"),Loc.T("calendar.category.results"),
            Loc.T("calendar.category.ex"),Loc.T("calendar.category.pay"),Loc.T("calendar.category.macro"),Loc.T("calendar.category.other")},0);
        calendarCategory.AccessibleName=Loc.T("calendar.import.category");
        calendarCategory.SelectedIndexChanged+=(_,_)=>Reload();
        backupCalendar.Text=Loc.T("econR5.backup");
        backupCalendar.Click+=(_,_)=>ExportCalendar(true);
        calendarRange.SelectedIndexChanged+=(_,_)=>Reload();
        calendarImpact.SelectedIndexChanged+=(_,_)=>Reload();
        calendarCountry.SelectedIndexChanged+=(_,_)=>{if(!updatingCountries)Reload();};
        relatedCalendarNews.Text=Loc.T("econR5.related");
        relatedCalendarNews.Click+=(_,_)=>ShowRelatedCalendarNews();
        foreach(var control in new Control[]{calendarRange,calendarImpact,calendarCountry,calendarCategory,relatedCalendarNews,onlineCalendar,eurostatCalendar,corporateCalendar,officialAnnouncements,calendarAuto,backupCalendar})
        {control.Visible=false;bar.Controls.Add(control);}
        exportCalendar.Text=Loc.T("econR5.export");
        exportCalendar.Click+=(_,_)=>ExportCalendar();
        bar.WrapContents=true;
        bar.Height=105;
        bar.Controls.Add(clusterFilter);bar.Controls.Add(refresh);bar.Controls.Add(export);
        activityKind.SetItems(new[]{"all","news","breaking","market","weather","hazard","calendar"}.Select(k=>Loc.T("p2.activity."+k)),0);
        activityRange.SetItems(new[]{"any","today","week","month"}.Select(k=>Loc.T("p2.activity."+k)),0);
        activityKind.AccessibleName=Loc.T("p2.activity.all");
        activityRange.AccessibleName=Loc.T("p2.activity.any");
        activityKind.SelectedIndexChanged+=(_,_)=>Reload();
        activityRange.SelectedIndexChanged+=(_,_)=>Reload();
        exportActivity.Text=Loc.T("p2.activity.export");
        exportActivity.Click+=(_,_)=>ExportActivity();
        bar.Controls.Add(activityKind);bar.Controls.Add(activityRange);bar.Controls.Add(exportActivity);
        evidence.Text=Loc.T("intelR5.compareSources");
        evidence.Click+=(_,_)=>CompareSelectedStory();
        mergeStories.Text=Loc.T("storyR5.merge");
        mergeStories.AccessibleName=mergeStories.Text;
        mergeStories.Width=Math.Max(180,TextRenderer.MeasureText(mergeStories.Text,mergeStories.Font).Width+32);
        mergeStories.Click+=(_,_)=>MergeSelectedStories();
        resetStories.Text=Loc.T("storyR5.reset");
        resetStories.AccessibleName=resetStories.Text;
        resetStories.Width=Math.Max(180,TextRenderer.MeasureText(resetStories.Text,resetStories.Font).Width+32);
        resetStories.Click+=(_,_)=>ResetSelectedStories();
        newTransaction.Text=Loc.T("intelR5.addTrade");
        newTransaction.Click+=(_,_)=>AddTransaction();
        openPortfolio.Text=Loc.T("intelR5.portfolio");
        openPortfolio.Click+=(_,_)=>host.ShowPortfolio();
        openAnalysis.Text=Loc.T("intelR5.charts");
        openAnalysis.Click+=(_,_)=>host.ShowAnalysis();
        searchBox.AccessibleName=Loc.T("intelR5.searchNews");
        searchBox.TextValueChanged+=(_,_)=>Reload();
        storyTimeline.Text=Loc.T("intelR5.storyTimeline");
        storyTimeline.Click+=(_,_)=>ShowStoryTimeline();
        bar.Controls.Add(searchBox);bar.Controls.Add(storyTimeline);
        focusReader.Text=Loc.T("intelR5.focus");
        focusReader.Click+=(_,_)=>ShowFocusReader();
        bar.Controls.Add(focusReader);
        analyticsButton.Text=Loc.T("intelR5.analytics");
        analyticsButton.Click+=(_,_)=>host.ShowAnalytics();
        bar.Controls.Add(analyticsButton);
        topicChoice.AccessibleName=Loc.T("intelR5.topicFilter");
        topicChoice.SelectedIndexChanged+=(_,_)=>{if(!updatingTopics)Reload();};
        bar.Controls.Add(topicChoice);
        mediaPlaylist.Text="Media Suite · M3U";
        mediaPlaylist.Click+=(_,_)=>ExportMediaPlaylist();
        bar.Controls.Add(exportWeekly);bar.Controls.Add(digestScope);bar.Controls.Add(digestDate);bar.Controls.Add(importCalendar);bar.Controls.Add(exportCalendar);
        bar.Controls.Add(evidence);bar.Controls.Add(mergeStories);bar.Controls.Add(resetStories);bar.Controls.Add(newTransaction);bar.Controls.Add(openPortfolio);bar.Controls.Add(openAnalysis);bar.Controls.Add(mediaPlaylist);
        bar.Height=195;
        details.AccessibleName=Loc.T("intelR5.details");
        Controls.Add(lines);Controls.Add(details);Controls.Add(summary);Controls.Add(bar);
        lines.SizeChanged+=(_,_)=>FitColumns();
        lines.ColumnWidthChanged+=(_,_)=>{if(!fittingColumns && lines.IsHandleCreated)manualColumnWidths=true;};
        lines.SelectedIndexChanged+=(_,_)=>{if(!rebuildingRows)ShowSelectionDetails();};
        lines.DoubleClick+=(_,_)=>OpenSelected();
        lines.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){OpenSelected();e.Handled=true;}};
        Theme.Changed+=ApplyLook;
        host.EntityTopicSaved+=Reload;
        Shown+=(_,_)=>{ApplyLook();Reload();FitColumns();};
    }

    private void FitColumns()
    {
        if(manualColumnWidths || fittingColumns || lines.Columns.Count!=2 || lines.ClientSize.Width<=0)return;
        var (name,detail)=AnalyticsForm.ColumnWidths(Math.Max(0,lines.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4));
        fittingColumns=true;
        try {lines.Columns[0].Width=name;lines.Columns[1].Width=detail;}
        finally {fittingColumns=false;}
    }

    private void ApplyLook()
    {
        if(IsDisposed)return;
        BackColor=Theme.Background;ForeColor=Theme.Text;
        summary.BackColor=Theme.Background;summary.ForeColor=Theme.TextMuted;
        lines.BackColor=details.BackColor=SystemInformation.HighContrast?SystemColors.Window:Theme.Surface;
        lines.ForeColor=details.ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:Theme.Text;
    }

    private void Reload()
    {
        if(IsDisposed || !IsHandleCreated)return;
        UpdateCalendarButtons();
        var sameView=displayedView==views.SelectedIndex;
        var prior=lines.SelectedIndices.Count==1?lines.SelectedIndices[0]:-1;
        string? selectedEventId=sameView && displayedView==4 && prior>=0 && prior<displayedEvents.Count?displayedEvents[prior].Id:null;
        (string Name,string Detail,string? Url)? selectedRow=sameView && prior>=0 && prior<visible.Count?visible[prior]:null;
        displayedView=views.SelectedIndex;
        visible.Clear();
        displayedClusters.Clear();
        displayedEvents.Clear();
        displayedActivity=Array.Empty<TimelineLine>();
        activityKind.Visible=activityRange.Visible=exportActivity.Visible=views.SelectedIndex==0;
        foreach(var control in new Control[]{calendarRange,calendarImpact,calendarCountry,calendarCategory,relatedCalendarNews,onlineCalendar,eurostatCalendar,corporateCalendar,officialAnnouncements,calendarAuto,backupCalendar})
            control.Visible=views.SelectedIndex==4;
        importCalendar.Visible=exportCalendar.Visible=views.SelectedIndex==4;
        var digestView=views.SelectedIndex is 0 or 1 or 2;
        export.Visible=exportWeekly.Visible=digestScope.Visible=digestDate.Visible=mediaPlaylist.Visible=digestView;
        clusterFilter.Visible=views.SelectedIndex==1;
        evidence.Visible=evidence.Enabled=views.SelectedIndex==1;
        mergeStories.Visible=resetStories.Visible=views.SelectedIndex==1;
        lines.MultiSelect=views.SelectedIndex==1;
        storyTimeline.Visible=views.SelectedIndex==1;
        searchBox.Visible=views.SelectedIndex is 1 or 2;
        focusReader.Visible=views.SelectedIndex is 1 or 2;
        topicChoice.Visible=views.SelectedIndex==2;
        if(topicChoice.Visible) FillTopicChoice();
        var digestOptions=new List<string>{Loc.T("intelR5.allNews"),Loc.T("intelR5.watchedNews")};
        var selectedTopic=topicChoice.Visible&&SelectedTopicFilter() is {} filter
            ?host.Config.TopicWatches.FirstOrDefault(t=>t.Enabled&&filter.TopicIds!.Contains(t.Id)):null;
        if(selectedTopic is not null)digestOptions.Add(Loc.T("intelR5.topicFilter")+" · "+selectedTopic.Name);
        // Losing the selected topic must not silently broaden its scope.
        // Fall back to an explicit all-news choice in the visible selector.
        int nextScope=digestScope.SelectedIndex==2&&selectedTopic is null?0:Math.Clamp(digestScope.SelectedIndex,0,digestOptions.Count-1);
        digestScope.SetItems(digestOptions,nextScope);
        newTransaction.Visible=openPortfolio.Visible=openAnalysis.Visible=views.SelectedIndex==3;
        var news=searchBox.Visible && !string.IsNullOrWhiteSpace(searchBox.Value)
            ? NewsSearch.Find(host.RecentNews,new NewsQuery(searchBox.Value))
            : host.RecentNews;
        switch(views.SelectedIndex)
        {
            case 1:
                var clusters=StoryExplorer.Cluster(news,null,host.Config.StoryGroupAssignments).AsEnumerable();
                clusters=clusterFilter.SelectedIndex switch
                {
                    1 => clusters.Where(g=>g.PublisherGroups>=2),
                    2 => clusters.Where(g=>g.PublisherGroups<2),
                    _ => clusters
                };
                displayedClusters.AddRange(clusters.Take(150));
                foreach(var g in displayedClusters)
                    visible.Add((g.Headline,
                        Loc.T("intelDetail.reports",g.Reports.Count,g.PublisherGroups,
                            g.LastUpdate==DateTimeOffset.MinValue?"—":$"{g.LastUpdate:dd/MM HH:mm}")+StoryNotes(g)
                            +(g.ManualGroupId is not null?" · "+Loc.T("storyR5.manual"):""),g.Key));
                break;
            case 2:
                // An explicit saved-topic filter must not mix in unrelated
                // emerging terms. The all-topics view retains both sections.
                if(topicChoice.SelectedIndex<=0)
                    foreach(var e in EmergingTopics.Find(news,DateTimeOffset.Now))
                        visible.Add((Loc.T("intelDetail.emerging",e.Term),
                            Loc.T("intelDetail.coverage",e.RecentReports,e.RecentPublishers),null));
                foreach(var m in TopicMatcher.Find(news,host.Config.TopicWatches,SelectedTopicFilter()))
                    visible.Add(($"{m.Topic.Name} · {m.Item.Title}",
                        $"{m.Score}/100 · {m.Item.Source} · {m.Item.PublishedAt.ToLocalTime():dd/MM/yyyy HH:mm}"+
                        Environment.NewLine+Loc.T("pk.matches.title.and.summary")+" "+string.Join(" · ",m.MatchedTerms)+
                        (m.RegionMatched?" · "+Loc.T("evidence.region")+": "+m.Topic.Region:""),m.Item.Url));
                break;
            case 4:
                RefreshCalendarCountries();
                displayedEvents.AddRange(SelectedCalendarEvents());
                foreach(var entry in displayedEvents)
                    visible.Add((entry.Title,$"{EconomicCalendar.DisplayDate(entry,Loc.IsGreek)} · {entry.Country} · {entry.Source} · {entry.Impact}/3 · A: {entry.Actual??"—"} / F: {entry.Forecast??"—"} / P: {entry.Previous??"—"}",entry.Url));
                break;
            case 3:
                foreach(var group in host.Config.PortfolioTransactions.GroupBy(x=>(Instrument:(x.InstrumentKey??"").Trim().ToUpperInvariant(), Currency:(x.Currency??"").Trim().ToUpperInvariant())).Take(100))
                {
                    try
                    {
                        var result=PortfolioLedger.Calculate(group);
                        var label=$"{group.Key.Instrument} · {group.Key.Currency}";
                        var avg=result.AverageUnitCost?.ToString("0.####")??"—";
                        var valuation=LedgerValuationText(group.Key.Instrument,group.Key.Currency,result);
                        visible.Add((label,Loc.T("intelDetail.ledger",$"{result.Units:0.####}",$"{result.CostBasis:0.00}",avg,$"{result.RealizedPnl:0.00}",$"{result.Dividends:0.00}",$"{result.NetRealizedIncome:0.00}",$"{result.Fees:0.00}",valuation),null));
                    }
                    catch(Exception ex) when(ex is InvalidOperationException or ArgumentException or OverflowException)
                    {
                        visible.Add(($"{group.Key.Instrument} · {group.Key.Currency}",Loc.T("intelDetail.ledgerInvalid"),null));
                    }
                }
                break;
            default:
                var events=host.ActivitySnapshot();
                var now=DateTimeOffset.Now;
                DateTimeOffset? since=activityRange.SelectedIndex switch
                {
                    1 => new DateTimeOffset(now.Date), 2 => now.AddDays(-7), 3 => now.AddDays(-30), _ => null
                };
                displayedActivity=SuiteTimeline.Build(news,events,500,
                    ActivityKinds[Math.Clamp(activityKind.SelectedIndex,0,ActivityKinds.Length-1)],since);
                foreach(var line in displayedActivity)
                    visible.Add((line.Title,
                        $"{(line.HistoricalYear is { } y ? y.ToString()+" · " : "")}{line.Category} · {line.Source} · {line.At:dd/MM HH:mm}",line.Url));
                break;
        }
        rebuildingRows=true;
        lines.BeginUpdate();
        try
        {
            lines.Items.Clear();
            foreach(var row in visible)
                lines.Items.Add(new ListViewItem(new[]{row.Name,row.Detail}));
            var restore=selectedEventId is not null
                ? displayedEvents.FindIndex(e=>string.Equals(e.Id,selectedEventId,StringComparison.Ordinal))
                : selectedRow is { } saved?visible.FindIndex(row=>row==saved):-1;
            if(restore>=0 && restore<lines.Items.Count)
            {
                lines.Items[restore].Selected=true;
                lines.Items[restore].Focused=true;
                lines.EnsureVisible(restore);
            }
            summary.Text=Loc.T("intelDetail.count",visible.Count);
        }
        finally {lines.EndUpdate();rebuildingRows=false;}
        ShowSelectionDetails();
    }

    internal static string CalendarDetail(EconomicEvent entry,bool greek)
    {
        string L(string el,string en)=>greek?el:en;
        var result=new List<string>
        {
            entry.Title,
            $"{EconomicCalendar.DisplayDate(entry,greek)} · {entry.Country} · {entry.Source}",
            $"{L("Πραγματικό","Actual")}: {entry.Actual??"—"} · {L("Πρόβλεψη","Forecast")}: {entry.Forecast??"—"} · {L("Προηγούμενο","Previous")}: {entry.Previous??"—"}"
        };
        if(!string.IsNullOrWhiteSpace(entry.Unit))result.Add($"{L("Μονάδα","Unit")}: {entry.Unit}");
        if(!string.IsNullOrWhiteSpace(entry.Period))result.Add($"{L("Περίοδος","Period")}: {entry.Period}");
        if(!string.IsNullOrWhiteSpace(entry.Revised))result.Add($"{L("Αναθεώρηση","Revision")}: {entry.Revised}");
        return string.Join(Environment.NewLine,result);
    }

    private void ShowSelectionDetails()
    {
        var index=lines.SelectedIndices.Count==1?lines.SelectedIndices[0]:-1;
        mergeStories.Enabled=displayedView==1 && lines.SelectedIndices.Count>=2;
        resetStories.Enabled=displayedView==1 && SelectedStoryGroups().Any(g=>g.ManualGroupId is not null);
        var valid=index>=0 && index<visible.Count;
        relatedCalendarNews.Enabled=displayedView==4 && valid && index<displayedEvents.Count;
        evidence.Enabled=storyTimeline.Enabled=displayedView==1 && valid && index<displayedClusters.Count;
        details.Text=valid?(displayedView==4 && index<displayedEvents.Count
            ? CalendarDetail(displayedEvents[index],Loc.IsGreek)
            : visible[index].Name+Environment.NewLine+visible[index].Detail):"";
        details.Visible=valid;
    }

    private string LedgerValuationText(string key,string currency,LedgerPosition position)
    {
        // Read-only: do not create a duplicate holding in Config.Portfolio or request new prices.
        if(position.Units==0)return Loc.T("intelDetail.closed");
        var inst=host.Config.Watchlist.FirstOrDefault(i=>string.Equals(
            $"{i.Source}|{i.Market}|{i.Code}",key,StringComparison.OrdinalIgnoreCase));
        if(inst is null || !PortfolioLedger.MatchesQuoteCurrency(inst,currency) ||
            !host.QuoteService.LatestByKey.TryGetValue(key,out var quote) ||
            PortfolioLedger.ValueAt(position,quote) is not { } v)
            return Loc.T("intelDetail.valuationMissing");
        var pct=v.Percent?.ToString("0.##")+"%";
        if(v.Percent is null)pct="—";
        var timing=quote.AsOf.ToLocalTime().ToString("dd/MM HH:mm");
        return Loc.T("intelDetail.valuation",$"{v.Value:0.00}",currency,$"{v.Unrealized:0.00}",pct,timing)+(quote.Delayed?" · "+Loc.T("intelDetail.delayed"):"");
    }

    /// <summary>N04/N05/N08: differing numbers, a shared origin and a named country, each shown as a hint for a person to judge.</summary>
    private static string StoryNotes(StoryCluster g)
    {
        var parts=new List<string>();
        foreach(var d in StoryAnalysis.Differences(g))
            parts.Add(d.Kind=="denial"
                ? (Loc.T("intelDetail.denial"))
                : Loc.T("intelDetail.numbers",string.Join(" / ",d.Values.Take(6))));
        foreach(var o in StoryAnalysis.CommonOrigins(g))
            parts.Add(o.Agency is { } a
                ? Loc.T("intelDetail.origin",a)
                : (Loc.T("intelDetail.same")));
        if(g.Reports.Count>0 && NewsGeo.Hint(g.Reports[0]) is { } geo) parts.Add(geo.CountryName);
        return parts.Count==0?"":" · "+string.Join(" · ",parts);
    }

    /// <summary>N17: the stories of the current view in a large, distraction-free reader.</summary>
    private void FillTopicChoice()
    {
        var enabled=host.Config.TopicWatches.Where(t=>t.Enabled).ToList();
        var keep=topicChoice.SelectedIndex>0&&topicChoice.SelectedIndex<=shownTopicIds.Count?shownTopicIds[topicChoice.SelectedIndex-1]:null;
        updatingTopics=true;
        shownTopicIds=enabled.Select(t=>t.Id).ToList();
        var names=new[]{Loc.T("intelDetail.allTopics")}.Concat(enabled.Select(t=>t.Name)).ToArray();
        topicChoice.SetItems(names,keep is null?0:Math.Max(0,shownTopicIds.IndexOf(keep)+1));
        updatingTopics=false;
    }

    private List<string> shownTopicIds=new();

    private TopicFilter? SelectedTopicFilter() =>
        topicChoice.SelectedIndex>0&&topicChoice.SelectedIndex<=shownTopicIds.Count
            ? new TopicFilter(TopicIds:new HashSet<string>{shownTopicIds[topicChoice.SelectedIndex-1]}) : null;

    private void ShowFocusReader()
    {
        var stories=host.RecentNews.Where(n=>n.Kind==NewsItemKind.News);
        if(!string.IsNullOrWhiteSpace(searchBox.Value)) stories=NewsSearch.Find(stories,new NewsQuery(searchBox.Value));
        var selected=lines.SelectedIndices.Count>0&&lines.SelectedIndices[0]<visible.Count?visible[lines.SelectedIndices[0]].Url:null;
        var list=stories.Take(200).ToList();
        var start=Math.Max(0,list.FindIndex(n=>n.Url==selected));
        using var reader=new FocusReaderForm(list,start);
        reader.ShowDialog(this);
    }

    internal static float StoryTimelineX(DateTimeOffset first,DateTimeOffset last,DateTimeOffset at,Rectangle plot,bool rtl)
    {
        double seconds=(last-first).TotalSeconds;
        double fraction=seconds<=0?0.5:Math.Clamp((at-first).TotalSeconds/seconds,0,1);
        return plot.Left+(float)((rtl?1-fraction:fraction)*plot.Width);
    }
    internal static int StoryTimelineIndexAt(IReadOnlyList<StoryTimelineEntry> entries,Rectangle plot,Point point,bool rtl,int selected=-1)
    {
        if(entries.Count==0||plot.Width<=0||!plot.Contains(point))return -1;
        var first=entries[0].At;var last=entries[^1].At;
        float best=float.MaxValue;var matches=new List<int>();
        for(int i=0;i<entries.Count;i++)
        {
            float distance=Math.Abs(StoryTimelineX(first,last,entries[i].At,plot,rtl)-point.X);
            if(distance<best-0.01f){best=distance;matches.Clear();matches.Add(i);}
            else if(Math.Abs(distance-best)<=0.01f)matches.Add(i);
        }
        int prior=matches.IndexOf(selected);
        return matches[(prior+1)%matches.Count];
    }
    private void ShowStoryTimeline()
    {
        var index=lines.SelectedIndices.Count==1?lines.SelectedIndices[0]:-1;
        if(index<0 || index>=displayedClusters.Count){summary.Text=Loc.T("intelDetail.selectCluster");return;}
        var entries=StoryAnalysis.Timeline(displayedClusters[index]).Take(50).ToArray();
        var hc=SystemInformation.HighContrast;
        using var timeline=new Form
        {
            Name="story-timeline",Text=Loc.T("intelDetail.timelineTimes"),StartPosition=FormStartPosition.CenterParent,
            Size=new Size(880,560),MinimumSize=new Size(540,360),AutoScaleMode=AutoScaleMode.Dpi,Font=Font,
            RightToLeft=RightToLeft,RightToLeftLayout=RightToLeftLayout,
            BackColor=hc?SystemColors.Window:Theme.Background,ForeColor=hc?SystemColors.WindowText:Theme.Text
        };
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(10)};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,Font.Height*2+12));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,Math.Max(76,Font.Height*4+10)));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,64));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,36));
        var header=new Label{Dock=DockStyle.Fill,Text=displayedClusters[index].Headline,AutoEllipsis=true,UseMnemonic=false};
        var rows=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,HideSelection=false,
            MultiSelect=false,RightToLeftLayout=Loc.IsRtl,AccessibleName=timeline.Text,Name="story-timeline-rows",
            BackColor=hc?SystemColors.Window:Theme.Surface,ForeColor=hc?SystemColors.WindowText:Theme.Text};
        rows.Columns.Add(Loc.T("hazard.detail.time"),160);
        rows.Columns.Add(Loc.T("mood.col.source"),170);
        rows.Columns.Add(Loc.T("mood.col.headline"),420);
        foreach(var entry in entries) rows.Items.Add(new ListViewItem(new[]{entry.At.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),entry.Source,entry.Title}));
        var detail=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,WordWrap=true,
            AccessibleName=Loc.T("intelR5.source"),BackColor=rows.BackColor,ForeColor=rows.ForeColor,
            Text=entries.Length==0?Loc.T("analyticsR5.notEnough"):Loc.T("intelDetail.timelineTimes")};
        void ShowEntry()
        {
            int i=rows.SelectedIndices.Count==1?rows.SelectedIndices[0]:-1;
            if(i<0||i>=entries.Length)return;
            var entry=entries[i];
            detail.Text=entry.At.ToLocalTime().ToString("dd/MM/yyyy HH:mm")+" · "+entry.Source+Environment.NewLine+Environment.NewLine+
                entry.Title+Environment.NewLine+entry.Url;
            detail.SelectionStart=0;
        }
        void OpenEntry()
        {
            int i=rows.SelectedIndices.Count==1?rows.SelectedIndices[0]:-1;
            if(i<0||i>=entries.Length||!NetGuard.IsPublicHttpUrl(entries[i].Url))return;
            try{Process.Start(new ProcessStartInfo(entries[i].Url){UseShellExecute=true});}
            catch(Exception ex) when(ex is InvalidOperationException or Win32Exception){}
        }
        var timePlot=new Panel{Dock=DockStyle.Fill,Name="story-timeline-plot",AccessibleName=timeline.Text,
            BackColor=rows.BackColor,ForeColor=rows.ForeColor,Margin=new Padding(0,0,0,6)};
        Rectangle Plot()=>new(16,Font.Height+8,Math.Max(0,timePlot.ClientSize.Width-32),Math.Max(0,timePlot.ClientSize.Height-Font.Height*2-12));
        timePlot.Paint+=(_,e)=>
        {
            var g=e.Graphics;var plot=Plot();
            if(entries.Length==0||plot.Width<=0||plot.Height<=0)
            {
                TextRenderer.DrawText(g,Loc.T("analyticsR5.notEnough"),Font,timePlot.ClientRectangle,timePlot.ForeColor,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);return;
            }
            var first=entries[0].At;var last=entries[^1].At;
            var selected=rows.SelectedIndices.Count==1?rows.SelectedIndices[0]:-1;
            var axis=plot.Top+plot.Height/2f;
            using var pen=new Pen(hc?SystemColors.WindowText:Theme.Border);
            using var brush=new SolidBrush(hc?SystemColors.WindowText:GalleryColorContrast.Readable(Theme.Accent,timePlot.BackColor));
            using var highlight=new Pen(hc?SystemColors.Highlight:timePlot.ForeColor,2);
            g.DrawLine(pen,plot.Left,axis,plot.Right,axis);
            foreach(var group in entries.Select((entry,i)=>(entry,i)).GroupBy(x=>x.entry.At))
            {
                var x=StoryTimelineX(first,last,group.Key,plot,Loc.IsRtl);
                g.FillEllipse(brush,x-4,axis-4,8,8);
                if(group.Count()>1)TextRenderer.DrawText(g,group.Count().ToString(),Font,new Point((int)x+4,(int)axis-18),timePlot.ForeColor);
                if(group.Any(item=>item.i==selected))g.DrawEllipse(highlight,x-8,axis-8,16,16);
            }
            var format="dd/MM HH:mm";
            var left=(Loc.IsRtl?last:first).ToLocalTime().ToString(format);
            var right=(Loc.IsRtl?first:last).ToLocalTime().ToString(format);
            TextRenderer.DrawText(g,left,Font,new Rectangle(plot.Left,plot.Bottom,plot.Width,Font.Height+2),timePlot.ForeColor,TextFormatFlags.Left);
            if(first!=last)TextRenderer.DrawText(g,right,Font,new Rectangle(plot.Left,plot.Bottom,plot.Width,Font.Height+2),timePlot.ForeColor,TextFormatFlags.Right);
            TextRenderer.DrawText(g,selected>=0?entries[selected].At.ToLocalTime().ToString("dd/MM/yyyy HH:mm")+" · "+entries[selected].Source:timeline.Text,
                Font,new Rectangle(8,0,Math.Max(1,timePlot.ClientSize.Width-16),Font.Height+4),timePlot.ForeColor,TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        };
        timePlot.MouseClick+=(_,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            int current=rows.SelectedIndices.Count==1?rows.SelectedIndices[0]:-1;
            int i=StoryTimelineIndexAt(entries,Plot(),e.Location,Loc.IsRtl,current);
            if(i<0)return;
            rows.SelectedIndices.Clear();rows.Items[i].Selected=true;rows.Items[i].EnsureVisible();
            timePlot.Invalidate();
        };
        timePlot.Resize+=(_,_)=>timePlot.Invalidate();
        rows.SelectedIndexChanged+=(_,_)=>{ShowEntry();timePlot.Invalidate();};
        rows.DoubleClick+=(_,_)=>OpenEntry();
        rows.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){OpenEntry();e.Handled=true;}};
        rows.ClientSizeChanged+=(_,_)=>
        {
            int width=Math.Max(320,rows.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4);
            rows.Columns[0].Width=Math.Max(130,width*23/100);rows.Columns[1].Width=Math.Max(95,width*21/100);
            rows.Columns[2].Width=Math.Max(120,width-rows.Columns[0].Width-rows.Columns[1].Width);
        };
        layout.Controls.Add(header,0,0);layout.Controls.Add(timePlot,0,1);layout.Controls.Add(rows,0,2);layout.Controls.Add(detail,0,3);
        timeline.Controls.Add(layout);
        timeline.ShowDialog(this);
    }

    private void OpenSelected()
    {
        if(views.SelectedIndex==1){CompareSelectedStory();return;}
        var index=lines.SelectedIndices.Count>0?lines.SelectedIndices[0]:-1;
        if(index<0 || index>=visible.Count)return;
        var url=visible[index].Url;
        if(!NetGuard.IsPublicHttpUrl(url))return;
        try{Process.Start(new ProcessStartInfo(url!) {UseShellExecute=true});}
        catch(Exception ex) when(ex is InvalidOperationException or Win32Exception){}
    }

    private NewsItem[] DigestItems(DateOnly ending, bool weekly)
    {
        var first=weekly?ending.AddDays(-6):ending;
        var archived=host.Config.ArchiveNews?host.Archive.BetweenDates(first,ending):Array.Empty<NewsItem>();
        var filter=digestScope.SelectedIndex==2?SelectedTopicFilter():null;
        if(digestScope.SelectedIndex==2&&(filter is null||!host.Config.TopicWatches.Any(t=>t.Enabled&&filter.TopicIds!.Contains(t.Id))))
            return Array.Empty<NewsItem>();
        return NewsDigest.Select(host.AvailableNewsForDigest(),archived,first,ending,
            digestScope.SelectedIndex>0?host.Config.TopicWatches:null,filter,weekly?200:120).ToArray();
    }

    private string DigestTitle(bool weekly)
    {
        var title=weekly?(Loc.T("intelDetail.weekly"))
            :(Loc.T("intelDetail.daily"));
        if(digestScope.SelectedIndex==2&&SelectedTopicFilter() is { } filter)
        {
            var topic=host.Config.TopicWatches.FirstOrDefault(t=>filter.TopicIds!.Contains(t.Id));
            if(topic is not null)return title+" · "+topic.Name;
        }
        return title+(digestScope.SelectedIndex>0?" · "+Loc.T("intelDetail.watched"):"");
    }

    private void ExportActivity()
    {
        if(views.SelectedIndex!=0)return;
        using var save=new SaveFileDialog { Title=Loc.T("p2.activity.export"), Filter="JSON (*.json)|*.json", DefaultExt="json", FileName="OpsisCrawler-activity.json" };
        if(save.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            SafeFile.WriteAllText(save.FileName,System.Text.Json.JsonSerializer.Serialize(displayedActivity,new System.Text.Json.JsonSerializerOptions { WriteIndented=true }));
            summary.Text=save.FileName;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException)
        { MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error); }
    }

    private void ExportDigest()
    {
        var ending=DateOnly.FromDateTime(digestDate.Value);
        var data=DigestItems(ending,false);
        var title=DigestTitle(false);
        var scope=host.Config.ArchiveNews?Loc.T("analyticsR5.archiveToggle"):Loc.T("analyticsDetail.archiveOff");
        using var save=new SaveFileDialog
        {
            Title=Loc.T("intelDetail.exportDaily"),
            Filter="HTML (*.html)|*.html",DefaultExt="html",
            FileName="OpsisNewsCrawler-"+ending.ToString("yyyyMMdd")+".html"
        };
        if(save.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            NewsDigest.SaveHtml(save.FileName,data,ending,title,scope);
            summary.Text=save.FileName;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
    }

    private void CompareSelectedStory()
    {
        var index=lines.SelectedIndices.Count==1?lines.SelectedIndices[0]:-1;
        if(index<0||index>=visible.Count||views.SelectedIndex!=1)return;
        if(index>=displayedClusters.Count)return;
        var cluster=displayedClusters[index];
        using var form=new P3EvidenceForm(cluster, selected =>
        {
            if(!StoryGrouping.TrySplit(host.Config.StoryGroupAssignments,cluster,selected,out var updated))
            {
                MessageBox.Show(this,Loc.T("storyR5.selectSplit"),Text);
                return false;
            }
            return SaveStoryGrouping(updated);
        }, host.Config.ArchiveNews ? new Func<string,IReadOnlyList<ArticleChange>>(host.Archive.ChangesFor) : null);
        if(form.ShowDialog(this)==DialogResult.OK)Reload();
    }

    private StoryCluster[] SelectedStoryGroups() =>
        lines.SelectedIndices.Cast<int>().Where(i=>i>=0 && i<displayedClusters.Count)
            .Select(i=>displayedClusters[i]).ToArray();

    private bool SaveStoryGrouping(Dictionary<string,string> updated)
    {
        var previous=host.Config.StoryGroupAssignments;
        host.Config.StoryGroupAssignments=updated;
        if(host.TrySaveConfig())return true;
        host.Config.StoryGroupAssignments=previous;
        MessageBox.Show(this,Loc.T("storyR5.saveFailed"),Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        return false;
    }

    private void MergeSelectedStories()
    {
        if(views.SelectedIndex!=1)return;
        var selected=SelectedStoryGroups();
        if(selected.Length<2){summary.Text=Loc.T("storyR5.selectMerge");return;}
        if(MessageBox.Show(this,Loc.T("storyR5.confirmMerge"),Text,MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        if(!StoryGrouping.TryMerge(host.Config.StoryGroupAssignments,selected,out var updated))
        {
            summary.Text=Loc.T("storyR5.limit");return;
        }
        if(SaveStoryGrouping(updated))Reload();
    }

    private void ResetSelectedStories()
    {
        if(views.SelectedIndex!=1)return;
        var selected=SelectedStoryGroups().Where(g=>g.ManualGroupId is not null).ToArray();
        if(selected.Length==0)return;
        if(MessageBox.Show(this,Loc.T("storyR5.confirmReset"),Text,MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        if(SaveStoryGrouping(StoryGrouping.Reset(host.Config.StoryGroupAssignments,selected)))Reload();
    }

    private void AddTransaction()
    {
        using var form=new P3TransactionForm(host);
        if(form.ShowDialog(this)==DialogResult.OK)Reload();
    }

    private void ExportMediaPlaylist()
    {
        using var save=new SaveFileDialog
        {
            Title=Loc.T("intelDetail.exportMedia"),
            Filter="M3U playlist (*.m3u)|*.m3u",DefaultExt="m3u",
            FileName="OpsisMediaSuite-News.m3u"
        };
        if(save.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            var media=host.RecentNews.Select(MediaSuiteBridge.FromNews)
                .Where(x=>x is not null).Cast<MediaSuiteAsset>().ToList();
            // Only streams explicitly selected in settings, never unauthorized rebroadcasts.
            media.AddRange(host.Config.LiveFeeds.Where(x=>x.Enabled)
                .Select(x=>new MediaSuiteAsset(x.Url,x.Name,"User configured",null))
                .Where(MediaSuiteBridge.IsSafeRemoteAsset));
            File.WriteAllText(save.FileName,MediaSuiteBridge.ExportM3u(media));
            summary.Text=Loc.T("intelDetail.playlistSaved");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
    }

    private void ExportWeeklyDigest()
    {
        var ending=DateOnly.FromDateTime(digestDate.Value);
        var data=DigestItems(ending,true);
        var title=DigestTitle(true);
        var scope=host.Config.ArchiveNews?Loc.T("analyticsR5.archiveToggle"):Loc.T("analyticsDetail.archiveOff");
        using var save=new SaveFileDialog
        {
            Title=Loc.T("intelDetail.weekly"),
            Filter="HTML (*.html)|*.html",DefaultExt="html",
            FileName="OpsisWeekly-"+ending.ToString("yyyyMMdd")+".html"
        };
        if(save.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            var html=WeeklyDigest.Html(data,ending,title,scope:scope);
            SafeFile.WriteAllText(save.FileName,html);
            summary.Text=save.FileName;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
    }

    private void ImportCalendar()
    {
        using var open=new OpenFileDialog {Filter="JSON / iCalendar (*.json;*.ics)|*.json;*.ics|JSON (*.json)|*.json|iCalendar (*.ics)|*.ics",Title=Loc.T("econR5.importTrusted")};
        if(open.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            var info=new FileInfo(open.FileName);
            if(info.Length>1_000_000)throw new InvalidDataException("Calendar exceeds 1 MB.");
            var bytes=BoundedLocalFile.Read(open.FileName,1_000_000) ?? throw new InvalidDataException("Calendar exceeds 1 MB.");
            using var reader=new StreamReader(new MemoryStream(bytes,writable:false));
            var content=reader.ReadToEnd();
            EconomicScheduleUpdate imported;
            if(Path.GetExtension(open.FileName).Equals(".ics",StringComparison.OrdinalIgnoreCase))
            {
                if(!ChooseIcsMetadata(out var source,out var country,out var category))return;
                imported=EconomicCalendar.ImportClassifiedIcsUpdate(content,source,country,category);
            }
            else imported=EconomicCalendar.ImportBackupOrEvents(content);
            // Cancellation-only files are valid updates; no network request is made.
            if(imported.Events.Count==0&&imported.CancelledIds.Count==0)throw new InvalidDataException(Loc.T("econR5.noEvents"));
            SaveCalendar(imported);
            views.SelectedIndex=4;Reload();
            summary.Text=Loc.T("econR5.imported",imported.Events.Count)+
                (imported.CancelledIds.Count>0?" · "+Loc.T("econR5.releases","iCalendar / JSON",imported.Events.Count,imported.CancelledIds.Count):"");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }

    private bool ChooseIcsMetadata(out string source,out string country,out string category)
    {
        source=country=category="";
        var sourceLabel=Loc.T("calendar.import.source");
        var countryLabel=Loc.T("calendar.import.country");
        var categoryLabel=Loc.T("calendar.import.category");
        using var dialog=new Form { Text=Loc.T("calendar.import.metadata"), StartPosition=FormStartPosition.CenterParent,
            FormBorderStyle=FormBorderStyle.FixedDialog, MaximizeBox=false, MinimizeBox=false,
            ClientSize=new Size(470,270), ShowInTaskbar=false, AutoScaleMode=AutoScaleMode.Dpi, Font=Font,
            BackColor=Theme.Background, ForeColor=Theme.Text, RightToLeft=Loc.IsRtl?RightToLeft.Yes:RightToLeft.No,
            RightToLeftLayout=Loc.IsRtl };
        using var panel=new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(12), ColumnCount=1, RowCount=7, AutoScroll=true };
        using var src=new TextBox { Dock=DockStyle.Top, MaxLength=300, Text="iCalendar import", AccessibleName=sourceLabel };
        using var region=new TextBox { Dock=DockStyle.Top, MaxLength=100, Text="—", AccessibleName=countryLabel };
        using var kind=new ComboBox { Dock=DockStyle.Top, DropDownStyle=ComboBoxStyle.DropDownList, AccessibleName=categoryLabel };
        kind.Items.AddRange(new[] {Loc.T("calendar.category.other"),Loc.T("calendar.category.macro"),Loc.T("calendar.category.results"),
            Loc.T("calendar.category.ex"),Loc.T("calendar.category.pay")});
        kind.SelectedIndex=0;
        using var submit=new Button { Text=Loc.T("settings.import"), DialogResult=DialogResult.OK, AutoSize=true };
        using var cancel=new Button { Text=Loc.T("calendar.import.cancel"), DialogResult=DialogResult.Cancel, AutoSize=true };
        using var buttons=new FlowLayoutPanel { Dock=DockStyle.Fill, AutoSize=true, FlowDirection=FlowDirection.RightToLeft };
        buttons.Controls.AddRange(new Control[]{cancel,submit});
        panel.Controls.Add(new Label { Text=sourceLabel, AutoSize=true });
        panel.Controls.Add(src);
        panel.Controls.Add(new Label { Text=countryLabel, AutoSize=true });
        panel.Controls.Add(region);
        panel.Controls.Add(new Label { Text=categoryLabel, AutoSize=true });
        panel.Controls.Add(kind);
        panel.Controls.Add(buttons);dialog.Controls.Add(panel);dialog.AcceptButton=submit;dialog.CancelButton=cancel;
        if(dialog.ShowDialog(this)!=DialogResult.OK)return false;
        source=src.Text;country=region.Text;
        category=kind.SelectedIndex switch {1=>"macro",2=>"results",3=>"dividend-ex",4=>"dividend-pay",_=>"other"};
        return true;
    }

    private bool ScheduleBlocked(bool eurostat) => eurostat ? eurostatScheduleBlocked : blsScheduleBlocked;

    private void UpdateCalendarButtons()
    {
        var idle=calendarDownload is null;
        onlineCalendar.Enabled=idle && !blsScheduleBlocked;
        eurostatCalendar.Enabled=idle && !eurostatScheduleBlocked;
        corporateCalendar.Enabled=idle && !DividendUnavailable;
    }

    private void BlockScheduleProvider(bool eurostat)
    {
        if(eurostat)eurostatScheduleBlocked=true;
        else blsScheduleBlocked=true;
        UpdateCalendarButtons();
        ConfigureCalendarTimer();
    }

    private void BlockDividendProvider()
    {
        dividendBlocked=true;
        UpdateCalendarButtons();
        ConfigureCalendarTimer();
    }

    private DateOnly NextAutomaticDividendDay(DateOnly today)
    {
        if(autoDividendBase!=today){autoDividendBase=today;autoDividendOffset=0;}
        var day=today.AddDays(autoDividendOffset);
        autoDividendOffset=(autoDividendOffset+1)%7;
        return day;
    }

    private void ConfigureCalendarTimer()
    {
        var selected=calendarAuto.SelectedIndex;
        var allowed=(selected is 1 or 3 or 5 && !blsScheduleBlocked) ||
            (selected is 2 or 3 or 5 && !eurostatScheduleBlocked) ||
            (selected is 4 or 5 && !DividendUnavailable);
        if(IsDisposed || Disposing || !Visible || views.SelectedIndex!=4 || !allowed)
        {
            calendarTimer?.Stop();
            calendarTimer?.Dispose();
            calendarTimer=null;
            return;
        }
        if(calendarTimer is not null)return;
        calendarTimer=new System.Windows.Forms.Timer {Interval=60*60*1000};
        calendarTimer.Tick+=async (_,_)=>await RefreshSelectedCalendarsAsync();
        calendarTimer.Start();
    }

    private async Task RefreshSelectedCalendarsAsync()
    {
        if(autoRefreshRunning || calendarDownload is not null || IsDisposed || !Visible || views.SelectedIndex!=4)return;
        UpdateCalendarButtons();ConfigureCalendarTimer();
        if(calendarTimer is null)return;
        autoRefreshRunning=true;
        var selection=calendarAuto.SelectedIndex;
        try
        {
            if(selection is 1 or 3 or 5 && !blsScheduleBlocked)await UpdateOnlineCalendarAsync(false);
            bool StillSelected()=>!IsDisposed && !Disposing && Visible && views.SelectedIndex==4 && calendarAuto.SelectedIndex==selection;
            if(StillSelected() && selection is 2 or 3 or 5 && !eurostatScheduleBlocked)
                await UpdateOnlineCalendarAsync(true);
            if(StillSelected() && selection is 4 or 5 && !DividendUnavailable && dividendBudget.CanReserve(DateTimeOffset.UtcNow))
                await FetchDividendDayAsync(NextAutomaticDividendDay(DateOnly.FromDateTime(DateTime.UtcNow)));
        }
        finally {autoRefreshRunning=false;}
    }

    private async Task UpdateOnlineCalendarAsync(bool eurostat)
    {
        if(calendarDownload is not null || IsDisposed || Disposing || !Visible || views.SelectedIndex!=4 || ScheduleBlocked(eurostat))return;
        using var request=new CancellationTokenSource();
        calendarDownload=request;
        UpdateCalendarButtons();
        var provider=eurostat?"Eurostat":"BLS";
        summary.Text=Loc.T("econR5.downloading", provider);
        try
        {
            var update=await EconomicCalendar.FetchUpdateAsync(eurostat,request.Token);
            if(request.IsCancellationRequested || IsDisposed || Disposing || views.SelectedIndex!=4)return;
            SaveCalendar(update);
            Reload();
            summary.Text=Loc.T("econR5.releases", provider, update.Events.Count, update.CancelledIds.Count);
        }
        catch(OperationCanceledException) when(request.IsCancellationRequested) { }
        catch(HttpRequestException ex) when(EconomicCalendar.IsAccessRefused(ex.StatusCode))
        {
            if(!IsDisposed && !Disposing)
            {
                BlockScheduleProvider(eurostat);
                if(Visible && views.SelectedIndex==4)
                    summary.Text=Loc.T("econR5.refused", provider);
            }
        }
        catch(Exception ex) when(ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
        {
            if(!IsDisposed && !Disposing && views.SelectedIndex==4 && !request.IsCancellationRequested)
                summary.Text=Loc.T("econR5.downloadFailed", provider);
        }
        finally
        {
            calendarDownload=null;
            if(!IsDisposed && !Disposing)UpdateCalendarButtons();
        }
    }

    private void OpenOfficialAnnouncements()
    {
        try { Process.Start(new ProcessStartInfo("https://athens.euronext.com/en/market-data/financial-calendar") { UseShellExecute=true }); }
        catch(Exception ex) when(ex is InvalidOperationException or Win32Exception) { }
    }

    private async Task UpdateCorporateCalendarAsync()
    {
        if(calendarDownload is not null || IsDisposed || Disposing || !Visible || views.SelectedIndex!=4 || DividendUnavailable)return;
        using var dialog=new Form { Text=Loc.T("dividendR5.title"),
            StartPosition=FormStartPosition.CenterParent, FormBorderStyle=FormBorderStyle.FixedDialog, MaximizeBox=false, MinimizeBox=false,
            ClientSize=new Size(440,180), ShowInTaskbar=false, AutoScaleMode=AutoScaleMode.Dpi, Font=Font,
            BackColor=Theme.Background, ForeColor=Theme.Text };
        using var panel=new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(12), ColumnCount=1, RowCount=4 };
        var utcToday=DateTime.UtcNow.Date;
        using var date=new DateTimePicker { Dock=DockStyle.Top, Format=DateTimePickerFormat.Short,
            MinDate=utcToday.AddDays(-EconomicCalendar.FreeDividendPastDays),
            MaxDate=utcToday.AddDays(EconomicCalendar.FreeDividendFutureDays), Value=utcToday, AccessibleName=Loc.T("dividendR5.exDate") };
        using var submit=new Button { Text=Loc.T("dividendR5.fetch"), DialogResult=DialogResult.OK, AutoSize=true };
        using var cancel=new Button { Text=Loc.T("calendar.import.cancel"), DialogResult=DialogResult.Cancel, AutoSize=true };
        using var buttons=new FlowLayoutPanel { Dock=DockStyle.Fill, AutoSize=true, FlowDirection=FlowDirection.RightToLeft };
        buttons.Controls.AddRange(new Control[]{cancel,submit});
        panel.Controls.Add(new Label { Text=Loc.T("dividendR5.usDate"), AutoSize=true });
        panel.Controls.Add(date);
        panel.Controls.Add(new Label { Text=Loc.T("dividendR5.note"), AutoSize=true });
        panel.Controls.Add(buttons);dialog.Controls.Add(panel);dialog.AcceptButton=submit;dialog.CancelButton=cancel;
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        await FetchDividendDayAsync(DateOnly.FromDateTime(date.Value));
    }

    private async Task FetchDividendDayAsync(DateOnly day)
    {
        if(IsDisposed || Disposing || !Visible || views.SelectedIndex!=4 || calendarDownload is not null || DividendUnavailable)return;
        // Recheck at request time: the dialog may have been open across UTC midnight.
        // Invalid dates must not consume the request budget or block a valid provider.
        if(!EconomicCalendar.IsFreeDividendDate(day,DateOnly.FromDateTime(DateTime.UtcNow)))
        {
            summary.Text=Loc.T("dividendR5.outsideWindow");
            return;
        }
        using var request=new CancellationTokenSource();
        calendarDownload=request;
        UpdateCalendarButtons();
        try
        {
            var now=DateTimeOffset.UtcNow;
            IReadOnlyList<EconomicEvent> events;
            if(cachedDividendDay==day && now-cachedDividendAt<TimeSpan.FromHours(1))events=cachedDividends;
            else
            {
                if(!dividendBudget.TryReserve(now))
                {
                    summary.Text=Loc.T("dividendR5.cooldown");
                    return;
                }
                events=await EconomicCalendar.FetchFreeDividendsAsync(day,request.Token);
                if(request.IsCancellationRequested || IsDisposed || Disposing || !Visible || views.SelectedIndex!=4)return;
                cachedDividendDay=day;cachedDividendAt=DateTimeOffset.UtcNow;cachedDividends=events;
            }
            if(request.IsCancellationRequested || IsDisposed || Disposing || !Visible || views.SelectedIndex!=4)return;
            SaveCalendar(EconomicCalendar.FromEvents(events));
            Reload();
            summary.Text=Loc.T("dividendR5.declared", events.Count);
        }
        catch(OperationCanceledException) when(request.IsCancellationRequested) { }
        catch(HttpRequestException ex) when(EconomicCalendar.IsAccessRefused(ex.StatusCode))
        {
            dividendBudget.Refuse();
            if(!IsDisposed && !Disposing)BlockDividendProvider();
            if(!request.IsCancellationRequested && !IsDisposed && !Disposing && Visible && views.SelectedIndex==4)
                summary.Text=Loc.T("dividendR5.refused");
        }
        catch(Exception ex) when(ex is ArgumentException or IOException or InvalidDataException or HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            if(!request.IsCancellationRequested && !IsDisposed && !Disposing && Visible && views.SelectedIndex==4)
                summary.Text=Loc.T("dividendR5.failed");
        }
        finally
        {
            calendarDownload=null;
            if(!IsDisposed && !Disposing)UpdateCalendarButtons();
        }
    }

    private void SaveCalendar(EconomicScheduleUpdate update)
    {
        var previous=host.Config.EconomicEvents;
        var previousCancellations=host.Config.EconomicCancellations;
        var merged=EconomicCalendar.ApplyPersistentUpdate(previous,previousCancellations,update);
        if(previous.SequenceEqual(merged.Events)&&previousCancellations.SequenceEqual(merged.Cancellations))return;
        host.Config.EconomicEvents=merged.Events;
        host.Config.EconomicCancellations=merged.Cancellations;
        bool saved=false;
        try{saved=host.TrySaveConfig();}
        finally
        {
            if(!saved)
            {
                host.Config.EconomicEvents=previous;
                host.Config.EconomicCancellations=previousCancellations;
            }
        }
        if(!saved)throw new IOException(Loc.T("dividendR5.saveFailed"));
    }

    private void RefreshCalendarCountries()
    {
        var selected=calendarCountry.SelectedIndex>=0 && calendarCountry.SelectedIndex<calendarCountries.Count?calendarCountries[calendarCountry.SelectedIndex]:"";
        var countries=host.Config.EconomicEvents.Select(x=>x.Country?.Trim()??"").Where(x=>x.Length>0)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x).Take(100).ToList();
        calendarCountries.Clear();calendarCountries.Add("");calendarCountries.AddRange(countries);
        updatingCountries=true;
        try {calendarCountry.SetItems(new[]{Loc.T("econR5.allCountries")}.Concat(countries),Math.Max(0,calendarCountries.FindIndex(x=>string.Equals(x,selected,StringComparison.OrdinalIgnoreCase))));}
        finally {updatingCountries=false;}
    }

    private IReadOnlyList<EconomicEvent> SelectedCalendarEvents()
    {
        var days=calendarRange.SelectedIndex switch {0=>7,1=>30,3=>30,_=>90};
        var country=calendarCountry.SelectedIndex>=0 && calendarCountry.SelectedIndex<calendarCountries.Count?calendarCountries[calendarCountry.SelectedIndex]:"";
        var category=calendarCategory.SelectedIndex switch {1=>"results",2=>"dividend-ex",3=>"dividend-pay",4=>"macro",5=>"other",_=>null};
        return EconomicCalendar.Select(host.Config.EconomicEvents,DateTimeOffset.Now,days,calendarImpact.SelectedIndex,country,calendarRange.SelectedIndex==3,category);
    }

    private void ShowRelatedCalendarNews()
    {
        var index=lines.SelectedIndices.Count>0?lines.SelectedIndices[0]:-1;
        if(views.SelectedIndex!=4||index<0||index>=displayedEvents.Count)return;
        var entry=displayedEvents[index];
        var reports=EconomicCalendar.RelatedNews(entry,host.RecentNews);
        if(reports.Count==0){summary.Text=Loc.T("econR5.noRelated");return;}
        var cluster=new StoryCluster(entry.Id,entry.Title,reports.Max(x=>x.PublishedAt),reports,
            reports.Select(BreakingEngine.Publisher).Select(PublisherIdentity.Canonical).Where(x=>x.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        using var form=new P3EvidenceForm(cluster);form.ShowDialog(this);
    }

    private void ExportCalendar(bool fullBackup=false)
    {
        using var save=new SaveFileDialog {Filter=fullBackup?"JSON (*.json)|*.json":"iCalendar (*.ics)|*.ics|JSON (*.json)|*.json",
            DefaultExt=fullBackup?"json":"ics", FileName=fullBackup?"OpsisEconomicCalendar-backup.json":"OpsisEconomicCalendar.ics"};
        if(save.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            var entries=fullBackup?host.Config.EconomicEvents:views.SelectedIndex==4?SelectedCalendarEvents():EconomicCalendar.Upcoming(host.Config.EconomicEvents,DateTimeOffset.Now,90);
            var json=fullBackup || save.FilterIndex==2 || Path.GetExtension(save.FileName).Equals(".json",StringComparison.OrdinalIgnoreCase);
            SafeFile.WriteAllText(save.FileName,fullBackup
                ?EconomicCalendar.ExportBackup(entries,host.Config.EconomicCancellations)
                :json?EconomicCalendar.ExportJson(entries):EconomicCalendar.ExportIcs(entries));
            summary.Text=save.FileName;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
    }

    /// <summary>In-memory admission only: no timer, retry, disk or credentials.
    /// Reserve before starting I/O so multiple windows cannot race the rate limit.
    /// Explicit refusal stops requests for this process, even after reopening a window.</summary>
    internal sealed class CorporateRequestBudget(TimeSpan interval)
    {
        private readonly object sync = new();
        private DateTimeOffset next;
        private bool refused;
        internal bool IsRefused { get { lock(sync)return refused; } }
        internal bool CanReserve(DateTimeOffset now)
        {
            lock(sync)return !refused && now>=next;
        }
        internal bool TryReserve(DateTimeOffset now)
        {
            lock(sync)
            {
                if(refused || now<next)return false;
                next=now+interval;
                return true;
            }
        }
        internal void Refuse() { lock(sync)refused=true; }
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing){calendarDownload?.Cancel();calendarTimer?.Stop();calendarTimer?.Dispose();calendarTimer=null;Theme.Changed-=ApplyLook;host.EntityTopicSaved-=Reload;}
        base.Dispose(disposing);
    }
}
