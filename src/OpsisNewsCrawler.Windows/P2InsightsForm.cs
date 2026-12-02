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
    private readonly FlatButton personalEarnings = new();
    private bool personalEarningsEnabled, personalEarningsBlocked;
    // One budget per provider for this process, shared across every calendar window.
    private static readonly CorporateRequestBudget personalEarningsBudget = new(TimeSpan.FromHours(1));
    private static readonly CorporateRequestBudget dividendBudget = new(TimeSpan.FromMinutes(1));
    private bool PersonalEarningsUnavailable => personalEarningsBlocked || personalEarningsBudget.IsRefused;
    private bool DividendUnavailable => dividendBlocked || dividendBudget.IsRefused;
    private IReadOnlyList<PersonalEarningsEstimate> personalEstimates = Array.Empty<PersonalEarningsEstimate>();
    private DateOnly? cachedDividendDay;
    private DateTimeOffset cachedDividendAt;
    private IReadOnlyList<EconomicEvent> cachedDividends = Array.Empty<EconomicEvent>();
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
    private readonly FlatButton newTransaction = new();
    private readonly FlatButton openPortfolio = new();
    private readonly FlatButton openAnalysis = new();
    private readonly FlatButton mediaPlaylist = new();
    private readonly FlatButton refresh = new();
    private readonly FlatComboBox clusterFilter = new() { Width=250 };
    private readonly List<StoryCluster> displayedClusters = new();
    private readonly FlatText searchBox = new() { Width=220 };
    private readonly FlatButton storyTimeline = new();
    private readonly FlatButton focusReader = new();
    private readonly FlatButton analyticsButton = new();
    private readonly FlatComboBox topicChoice = new() { Width=220 };
    private bool updatingTopics;
    private readonly Label summary = new() { Dock=DockStyle.Bottom, Height=34, AutoEllipsis=true };
    private readonly ListView lines = new()
    {
        Dock=DockStyle.Fill, View=View.Details, FullRowSelect=true,
        GridLines=false, HideSelection=false, MultiSelect=false
    };
    private readonly List<(string Name, string Detail, string? Url)> visible = new();

    public P2InsightsForm(TickerHost host)
    {
        this.host=host;
        Text=Loc.IsGreek ? "Opsis News Crawler 0.30.1 — Κέντρο πληροφοριών" : "Opsis News Crawler 0.30.1 — Intelligence";
        StartPosition=FormStartPosition.CenterParent;
        Size=new Size(1060,680);
        MinimumSize=new Size(720,460);
        Font=new Font("Segoe UI",9.5f);
        AutoScaleMode=AutoScaleMode.Dpi;
        lines.Columns.Add(Loc.IsGreek ? "Γεγονός / είδηση" : "Event / story",690);
        lines.Columns.Add(Loc.IsGreek ? "Πηγή / στοιχεία" : "Source / details",290);
        lines.AccessibleRole=AccessibleRole.List;
        lines.AccessibleName=Loc.IsGreek ? "Ροή πληροφοριών" : "Intelligence feed";
        // Navigation stays first; the scrollable toolbar keeps every action reachable at minimum size.
        bar.Controls.Add(views);
        views.SetItems(Loc.IsGreek ?
            new[]{"Χρονολόγιο","Ομάδες ειδήσεων","Παρακολούθηση θεμάτων","Συναλλαγές χαρτοφυλακίου","Οικονομικό ημερολόγιο"}
            :new[]{"Timeline","Story clusters","Topic watchlist","Portfolio transactions","Economic calendar"},0);
        views.SelectedIndexChanged+=(_,_)=>{if(views.SelectedIndex!=4){calendarDownload?.Cancel();ClearPersonalEarnings();}ConfigureCalendarTimer();Reload();};
        clusterFilter.SetItems(Loc.IsGreek ? new[]{ "Όλες οι ομάδες", "Πολλαπλές ομάδες εκδοτών", "Μία ή άγνωστη ομάδα" }
            : new[]{ "All clusters", "Multiple publisher groups", "One or unknown group" },0);
        clusterFilter.Visible=false;
        clusterFilter.SelectedIndexChanged+=(_,_)=>Reload();
        refresh.Text=Loc.IsGreek?"Ανανέωση προβολής":"Refresh view";
        refresh.Click+=(_,_)=>Reload();
        export.Text=Loc.IsGreek?"Εξαγωγή HTML ημέρας":"Export daily HTML";
        export.Click+=(_,_)=>ExportDigest();
        exportWeekly.Text=Loc.IsGreek?"Εβδομάδα HTML":"Weekly HTML";
        exportWeekly.Click+=(_,_)=>ExportWeeklyDigest();
        digestScope.SetItems(Loc.IsGreek ? new[]{ "Σύνοψη: όλες οι ειδήσεις", "Σύνοψη: ενεργά θέματα" }
            : new[]{ "Digest: all news", "Digest: enabled watchlists" },0);
        digestScope.AccessibleName=Loc.IsGreek?"Περιεχόμενο σύνοψης":"Digest scope";
        digestDate.AccessibleName=Loc.IsGreek?"Ημερομηνία λήξης σύνοψης":"Digest ending date";
        digestDate.MinDate=DateTime.Today.AddYears(-5);
        digestDate.MaxDate=DateTime.Today;
        digestDate.Value=DateTime.Today;
        importCalendar.Text=Loc.IsGreek?"Εισαγωγή ημερολογίου":"Import calendar";
        importCalendar.Click+=(_,_)=>ImportCalendar();
        onlineCalendar.Text=Loc.IsGreek?"Ενημέρωση BLS (ΗΠΑ)":"Update BLS (US)";
        onlineCalendar.Click+=async (_,_)=>await UpdateOnlineCalendarAsync(false);
        eurostatCalendar.Text=Loc.IsGreek?"Ενημέρωση Eurostat (ΕΕ)":"Update Eurostat (EU)";
        eurostatCalendar.Click+=async (_,_)=>await UpdateOnlineCalendarAsync(true);
        corporateCalendar.Text=Loc.IsGreek?"Δωρεάν μερίσματα ΗΠΑ":"Free US dividends";
        corporateCalendar.Click+=async (_,_)=>await UpdateCorporateCalendarAsync();
        officialAnnouncements.Text=Loc.IsGreek?"Επίσημο ημερολόγιο ΧΑ":"Official Athens calendar";
        officialAnnouncements.Click+=(_,_)=>OpenOfficialAnnouncements();
        UpdatePersonalEarningsButton();
        personalEarnings.Click+=async (_,_)=>await TogglePersonalEarningsAsync();
        eurostatCalendar.Visible=false;
        onlineCalendar.Visible=false;
        calendarAuto.SetItems(Loc.IsGreek ? new[]{"Αυτόματη ενημέρωση: όχι","Ανά ώρα: BLS","Ανά ώρα: Eurostat","Ανά ώρα: και οι δύο","Ανά ώρα: μερίσματα (7 ημέρες)","Ανά ώρα: όλες οι πηγές"}
            : new[]{"Auto refresh: off","Hourly: BLS","Hourly: Eurostat","Hourly: both","Hourly: dividends (7 days)","Hourly: all sources"},0);
        calendarAuto.AccessibleName=Loc.IsGreek?"Αυτόματη ενημέρωση όσο είναι ανοιχτό το ημερολόγιο":"Auto refresh while calendar is open";
        calendarAuto.SelectedIndexChanged+=(_,_)=>{calendarDownload?.Cancel();ConfigureCalendarTimer();};
        VisibleChanged+=(_,_)=>{if(!Visible){calendarDownload?.Cancel();ClearPersonalEarnings();if(!IsDisposed && !Disposing)Reload();}ConfigureCalendarTimer();};
        calendarRange.SetItems(Loc.IsGreek ? new[]{ "Επόμενες 7 ημέρες", "Επόμενες 30 ημέρες", "Επόμενες 90 ημέρες", "Προηγούμενες 30 ημέρες" }
            : new[]{ "Next 7 days", "Next 30 days", "Next 90 days", "Previous 30 days" },2);
        calendarImpact.SetItems(Loc.IsGreek ? new[]{ "Όλες οι επιπτώσεις", "Επίπεδο 1+", "Επίπεδο 2+", "Επίπεδο 3" }
            : new[]{ "All impact levels", "Level 1+", "Level 2+", "Level 3" },0);
        calendarCategory.SetItems(new[]{Loc.T("calendar.category.all"),Loc.T("calendar.category.results"),
            Loc.T("calendar.category.ex"),Loc.T("calendar.category.pay"),Loc.T("calendar.category.macro"),Loc.T("calendar.category.other")},0);
        calendarCategory.AccessibleName=Loc.T("calendar.import.category");
        calendarCategory.SelectedIndexChanged+=(_,_)=>Reload();
        backupCalendar.Text=Loc.IsGreek?"Πλήρες αντίγραφο JSON":"Full JSON backup";
        backupCalendar.Click+=(_,_)=>ExportCalendar(true);
        calendarRange.SelectedIndexChanged+=(_,_)=>Reload();
        calendarImpact.SelectedIndexChanged+=(_,_)=>Reload();
        calendarCountry.SelectedIndexChanged+=(_,_)=>{if(!updatingCountries)Reload();};
        relatedCalendarNews.Text=Loc.IsGreek?"Συναφείς ειδήσεις":"Related headlines";
        relatedCalendarNews.Click+=(_,_)=>ShowRelatedCalendarNews();
        foreach(var control in new Control[]{calendarRange,calendarImpact,calendarCountry,calendarCategory,relatedCalendarNews,onlineCalendar,eurostatCalendar,corporateCalendar,officialAnnouncements,personalEarnings,calendarAuto,backupCalendar})
        {control.Visible=false;bar.Controls.Add(control);}
        exportCalendar.Text=Loc.IsGreek?"Εξαγωγή ημερολογίου":"Export calendar";
        exportCalendar.Click+=(_,_)=>ExportCalendar();
        bar.WrapContents=true;
        bar.Height=105;
        bar.Controls.Add(clusterFilter);bar.Controls.Add(refresh);bar.Controls.Add(export);
        evidence.Text=Loc.IsGreek?"Σύγκριση πηγών":"Compare sources";
        evidence.Click+=(_,_)=>CompareSelectedStory();
        newTransaction.Text=Loc.IsGreek?"Νέα συναλλαγή":"Add trade";
        newTransaction.Click+=(_,_)=>AddTransaction();
        openPortfolio.Text=Loc.IsGreek?"Υπάρχον χαρτοφυλάκιο":"Existing portfolio";
        openPortfolio.Click+=(_,_)=>host.ShowPortfolio();
        openAnalysis.Text=Loc.IsGreek?"Γραφήματα αγορών":"Market charts";
        openAnalysis.Click+=(_,_)=>host.ShowAnalysis();
        searchBox.AccessibleName=Loc.IsGreek?"Αναζήτηση στις ειδήσεις":"Search the news";
        searchBox.TextValueChanged+=(_,_)=>Reload();
        storyTimeline.Text=Loc.IsGreek?"Χρονολόγιο ιστορίας":"Story timeline";
        storyTimeline.Click+=(_,_)=>ShowStoryTimeline();
        bar.Controls.Add(searchBox);bar.Controls.Add(storyTimeline);
        focusReader.Text=Loc.IsGreek?"Λειτουργία εστίασης":"Focus mode";
        focusReader.Click+=(_,_)=>ShowFocusReader();
        bar.Controls.Add(focusReader);
        analyticsButton.Text=Loc.IsGreek?"Αναλύσεις":"Analytics";
        analyticsButton.Click+=(_,_)=>host.ShowAnalytics();
        bar.Controls.Add(analyticsButton);
        topicChoice.AccessibleName=Loc.IsGreek?"Φίλτρο θέματος":"Topic filter";
        topicChoice.SelectedIndexChanged+=(_,_)=>{if(!updatingTopics)Reload();};
        bar.Controls.Add(topicChoice);
        mediaPlaylist.Text=Loc.IsGreek?"Media Suite · M3U":"Media Suite · M3U";
        mediaPlaylist.Click+=(_,_)=>ExportMediaPlaylist();
        bar.Controls.Add(exportWeekly);bar.Controls.Add(digestScope);bar.Controls.Add(digestDate);bar.Controls.Add(importCalendar);bar.Controls.Add(exportCalendar);
        bar.Controls.Add(evidence);bar.Controls.Add(newTransaction);bar.Controls.Add(openPortfolio);bar.Controls.Add(openAnalysis);bar.Controls.Add(mediaPlaylist);
        bar.Height=195;
        Controls.Add(lines);Controls.Add(summary);Controls.Add(bar);
        lines.SizeChanged+=(_,_)=>FitColumns();
        lines.DoubleClick+=(_,_)=>OpenSelected();
        lines.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){OpenSelected();e.Handled=true;}};
        Theme.Changed+=ApplyLook;
        Shown+=(_,_)=>{ApplyLook();Reload();FitColumns();};
    }

    private void FitColumns()
    {
        if(lines.Columns.Count!=2 || lines.ClientSize.Width<300)return;
        var width=lines.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4;
        lines.Columns[0].Width=Math.Max(120,width*45/100);
        lines.Columns[1].Width=Math.Max(120,width-lines.Columns[0].Width);
    }

    private void ApplyLook()
    {
        if(IsDisposed)return;
        BackColor=Theme.Background;ForeColor=Theme.Text;
        summary.BackColor=Theme.Background;summary.ForeColor=Theme.TextMuted;
        lines.BackColor=Theme.Surface;lines.ForeColor=Theme.Text;
    }

    private void Reload()
    {
        if(IsDisposed || !IsHandleCreated)return;
        if(personalEarningsEnabled && PersonalEarningsUnavailable)ClearPersonalEarnings();
        UpdateCalendarButtons();
        visible.Clear();
        displayedClusters.Clear();
        displayedEvents.Clear();
        foreach(var control in new Control[]{calendarRange,calendarImpact,calendarCountry,calendarCategory,relatedCalendarNews,onlineCalendar,eurostatCalendar,corporateCalendar,officialAnnouncements,personalEarnings,calendarAuto,backupCalendar})
            control.Visible=views.SelectedIndex==4;
        importCalendar.Visible=exportCalendar.Visible=views.SelectedIndex==4;
        var digestView=views.SelectedIndex is 0 or 1 or 2;
        export.Visible=exportWeekly.Visible=digestScope.Visible=digestDate.Visible=mediaPlaylist.Visible=digestView;
        clusterFilter.Visible=views.SelectedIndex==1;
        evidence.Visible=evidence.Enabled=views.SelectedIndex==1;
        storyTimeline.Visible=views.SelectedIndex==1;
        searchBox.Visible=views.SelectedIndex is 1 or 2;
        focusReader.Visible=views.SelectedIndex is 1 or 2;
        topicChoice.Visible=views.SelectedIndex==2;
        if(topicChoice.Visible) FillTopicChoice();
        newTransaction.Visible=openPortfolio.Visible=openAnalysis.Visible=views.SelectedIndex==3;
        var news=searchBox.Visible && !string.IsNullOrWhiteSpace(searchBox.Value)
            ? NewsSearch.Find(host.RecentNews,new NewsQuery(searchBox.Value))
            : host.RecentNews;
        switch(views.SelectedIndex)
        {
            case 1:
                var clusters=StoryExplorer.Cluster(news).AsEnumerable();
                clusters=clusterFilter.SelectedIndex switch
                {
                    1 => clusters.Where(g=>g.PublisherGroups>=2),
                    2 => clusters.Where(g=>g.PublisherGroups<2),
                    _ => clusters
                };
                displayedClusters.AddRange(clusters.Take(150));
                foreach(var g in displayedClusters)
                    visible.Add((g.Headline,
                        (Loc.IsGreek
                            ? $"{g.Reports.Count} δημοσιεύματα · {g.PublisherGroups} ομάδες εκδοτών · {g.LastUpdate:dd/MM HH:mm}"
                            : $"{g.Reports.Count} reports · {g.PublisherGroups} publisher groups · {g.LastUpdate:dd/MM HH:mm}")+StoryNotes(g),g.Key));
                break;
            case 2:
                foreach(var e in EmergingTopics.Find(host.RecentNews,DateTimeOffset.Now))
                    visible.Add((Loc.IsGreek?$"Αναδυόμενο θέμα: {e.Term}":$"Emerging term: {e.Term}",
                        Loc.IsGreek?$"{e.RecentReports} τίτλοι · {e.RecentPublishers} εκδότες · κάλυψη, όχι επαλήθευση":$"{e.RecentReports} headlines · {e.RecentPublishers} publishers · coverage, not verification",null));
                foreach(var m in TopicMatcher.Find(news,host.Config.TopicWatches,SelectedTopicFilter()))
                    visible.Add(($"{m.Topic.Name} · {m.Item.Title}",$"{m.Score}/100 · {m.Item.Source}",m.Item.Url));
                break;
            case 4:
                RefreshCalendarCountries();
                displayedEvents.AddRange(DisplayCalendarEvents());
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
                        visible.Add((label,Loc.IsGreek
                            ? $"{result.Units:0.####} μον. · κόστος {result.CostBasis:0.00} · μ.ό. {avg} · κέρδη {result.RealizedPnl:0.00} · μερίσματα {result.Dividends:0.00} · καθαρά {result.NetRealizedIncome:0.00} · προμήθειες {result.Fees:0.00} · {valuation}"
                            : $"{result.Units:0.####} units · cost {result.CostBasis:0.00} · avg {avg} · realized {result.RealizedPnl:0.00} · dividends {result.Dividends:0.00} · net {result.NetRealizedIncome:0.00} · fees {result.Fees:0.00} · {valuation}",null));
                    }
                    catch(Exception ex) when(ex is InvalidOperationException or ArgumentException or OverflowException)
                    {
                        visible.Add(($"{group.Key.Instrument} · {group.Key.Currency}",Loc.IsGreek?"Μη συνεπές ιστορικό συναλλαγών":"Inconsistent transaction ledger",null));
                    }
                }
                break;
            default:
                var events=SuiteEventHub.Snapshot().Select(e=>
                    new TimelineEvent(e.Key,e.Title,e.Kind.ToString(),e.At,e.HistoricalYear,e.Origin,e.Url));
                foreach(var line in SuiteTimeline.Build(news,events,200))
                    visible.Add((line.Title,
                        $"{(line.HistoricalYear is { } y ? y.ToString()+" · " : "")}{line.Category} · {line.Source} · {line.At:dd/MM HH:mm}",line.Url));
                break;
        }
        lines.BeginUpdate();
        try
        {
            lines.Items.Clear();
            foreach(var row in visible)
                lines.Items.Add(new ListViewItem(new[]{row.Name,row.Detail}));
            summary.Text=Loc.IsGreek?$"Εγγραφές: {visible.Count} · Εκτός σύνδεσης · Τα δεδομένα πηγών μπορεί να καθυστερούν."
                :$"Items: {visible.Count} · Offline view · Source data may be delayed.";
        }
        finally {lines.EndUpdate();}
    }

    private string LedgerValuationText(string key,string currency,LedgerPosition position)
    {
        // Read-only: do not create a duplicate holding in Config.Portfolio or request new prices.
        if(position.Units==0)return Loc.IsGreek?"Κλειστή θέση":"Closed position";
        var inst=host.Config.Watchlist.FirstOrDefault(i=>string.Equals(
            $"{i.Source}|{i.Market}|{i.Code}",key,StringComparison.OrdinalIgnoreCase));
        if(inst is null || !PortfolioLedger.MatchesQuoteCurrency(inst,currency) ||
            !host.QuoteService.LatestByKey.TryGetValue(key,out var quote) ||
            PortfolioLedger.ValueAt(position,quote) is not { } v)
            return Loc.IsGreek?"Αποτίμηση μη διαθέσιμη (τιμή/νόμισμα)":"Valuation unavailable (quote/currency)";
        var pct=v.Percent?.ToString("0.##")+"%";
        if(v.Percent is null)pct="—";
        var timing=quote.AsOf.ToLocalTime().ToString("dd/MM HH:mm");
        return Loc.IsGreek
            ? $"Αξία {v.Value:0.00} {currency} · μη πραγματοποιημένα {v.Unrealized:0.00} ({pct}) · {timing}"+(quote.Delayed?" · καθυστέρηση":"")
            : $"Value {v.Value:0.00} {currency} · unrealized {v.Unrealized:0.00} ({pct}) · {timing}"+(quote.Delayed?" · delayed":"");
    }

    /// <summary>N04/N05/N08: differing numbers, a shared origin and a named country, each shown as a hint for a person to judge.</summary>
    private static string StoryNotes(StoryCluster g)
    {
        var parts=new List<string>();
        foreach(var d in StoryAnalysis.Differences(g))
            parts.Add(d.Kind=="denial"
                ? (Loc.IsGreek?"ορισμένοι αναφέρουν διάψευση":"some report a denial")
                : (Loc.IsGreek?"διαφορετικοί αριθμοί: ":"differing numbers: ")+string.Join(" / ",d.Values.Take(6)));
        foreach(var o in StoryAnalysis.CommonOrigins(g))
            parts.Add(o.Agency is { } a
                ? (Loc.IsGreek?"κοινή πηγή: ":"shared origin: ")+a
                : (Loc.IsGreek?"ίδιο κείμενο σε πολλούς":"same text in several outlets"));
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
        var names=new[]{Loc.IsGreek?"Όλα τα θέματα":"All topics"}.Concat(enabled.Select(t=>t.Name)).ToArray();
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

    private void ShowStoryTimeline()
    {
        var index=lines.SelectedIndices.Count>0?lines.SelectedIndices[0]:-1;
        if(index<0 || index>=displayedClusters.Count){summary.Text=Loc.IsGreek?"Διάλεξε μια ομάδα ειδήσεων.":"Select a story cluster.";return;}
        var entries=StoryAnalysis.Timeline(displayedClusters[index]).Take(30)
            .Select(t=>$"{t.At.ToLocalTime():dd/MM HH:mm}  {t.Source}  —  {t.Title}");
        MessageBox.Show(this,string.Join(Environment.NewLine,entries),Loc.IsGreek?"Χρονολόγιο ιστορίας (ώρες δημοσίευσης)":"Story timeline (publication times)");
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
        var rows=host.RecentNews.Where(n=>n.Kind==NewsItemKind.News &&
            DateOnly.FromDateTime(n.PublishedAt.LocalDateTime) is var day && day>=first && day<=ending)
            .OrderByDescending(n=>n.PublishedAt).Take(1000).ToArray();
        if(digestScope.SelectedIndex!=1)return rows;
        var matches=TopicMatcher.Find(rows,host.Config.TopicWatches).Select(x=>x.Item).ToHashSet();
        return rows.Where(matches.Contains).ToArray();
    }

    private string DigestTitle(bool weekly)
    {
        var title=weekly?(Loc.IsGreek?"Εβδομαδιαία σύνοψη":"Weekly digest")
            :(Loc.IsGreek?"Ημερήσια σύνοψη":"Daily digest");
        return title+(digestScope.SelectedIndex==1?(Loc.IsGreek?" · Θέματα παρακολούθησης":" · Watched topics"):"");
    }

    private void ExportDigest()
    {
        var ending=DateOnly.FromDateTime(digestDate.Value);
        var data=DigestItems(ending,false);
        using var save=new SaveFileDialog
        {
            Title=Loc.IsGreek?"Εξαγωγή ημερήσιας σύνοψης":"Export daily digest",
            Filter="HTML (*.html)|*.html",DefaultExt="html",
            FileName="OpsisNewsCrawler-"+ending.ToString("yyyyMMdd")+".html"
        };
        if(save.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            NewsDigest.SaveHtml(save.FileName,data,ending,DigestTitle(false));
            summary.Text=save.FileName;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
    }

    private void CompareSelectedStory()
    {
        var index=lines.SelectedIndices.Count>0?lines.SelectedIndices[0]:-1;
        if(index<0||index>=visible.Count||views.SelectedIndex!=1)return;
        if(index>=displayedClusters.Count)return;
        var cluster=displayedClusters[index];
        using var form=new P3EvidenceForm(cluster);
        form.ShowDialog(this);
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
            Title=Loc.IsGreek?"Εξαγωγή πηγών πολυμέσων για Media Suite":"Export media links for Media Suite",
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
            summary.Text=Loc.IsGreek?"Αποθηκεύτηκε λίστα συνδέσμων. Ανοίξτε την στο Media Suite."
                :"Saved source playlist. Open it from Media Suite.";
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
        using var save=new SaveFileDialog
        {
            Title=Loc.IsGreek?"Εβδομαδιαία σύνοψη":"Weekly digest",
            Filter="HTML (*.html)|*.html",DefaultExt="html",
            FileName="OpsisWeekly-"+ending.ToString("yyyyMMdd")+".html"
        };
        if(save.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            var html=WeeklyDigest.Html(data,ending,DigestTitle(true));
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
        using var open=new OpenFileDialog {Filter="JSON / iCalendar (*.json;*.ics)|*.json;*.ics|JSON (*.json)|*.json|iCalendar (*.ics)|*.ics",Title=Loc.IsGreek?
            "Εισαγωγή οικονομικού ημερολογίου από αξιόπιστο αρχείο":"Import economic calendar from trusted file"};
        if(open.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            var info=new FileInfo(open.FileName);
            if(info.Length>1_000_000)throw new InvalidDataException("Calendar exceeds 1 MB.");
            var bytes=BoundedLocalFile.Read(open.FileName,1_000_000) ?? throw new InvalidDataException("Calendar exceeds 1 MB.");
            using var reader=new StreamReader(new MemoryStream(bytes,writable:false));
            var content=reader.ReadToEnd();
            IReadOnlyList<EconomicEvent> imported;
            if(Path.GetExtension(open.FileName).Equals(".ics",StringComparison.OrdinalIgnoreCase))
            {
                if(!ChooseIcsMetadata(out var source,out var country,out var category))return;
                imported=EconomicCalendar.ImportClassifiedIcs(content,source,country,category);
            }
            else imported=EconomicCalendar.ImportJson(content);
            var existing=host.Config.EconomicEvents;
            // Duplicates are replaced by stable ID; imported data never triggers automatic downloads.
            if(imported.Count==0)throw new InvalidDataException(Loc.IsGreek?"Δεν βρέθηκαν έγκυρα γεγονότα.":"No valid events found.");
            SaveCalendar(EconomicCalendar.Merge(existing,imported));
            views.SelectedIndex=4;Reload();
            summary.Text=Loc.IsGreek?$"Εισαγωγή: {imported.Count} γεγονότα":$"Imported {imported.Count} calendar events";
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
        personalEarnings.Enabled=idle && !PersonalEarningsUnavailable;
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

    private void UpdatePersonalEarningsButton()
    {
        personalEarnings.Text=Loc.IsGreek
            ? (personalEarningsEnabled?"Προσωπικές εκτιμήσεις: ανά ώρα (διακοπή)":"Προσωπικές εκτιμήσεις: ενεργοποίηση")
            : (personalEarningsEnabled?"Personal estimates: hourly (stop)":"Personal estimates: enable");
        personalEarnings.AccessibleName=personalEarnings.Text;
    }

    private void ClearPersonalEarnings()
    {
        personalEarningsEnabled=false;
        personalEstimates=Array.Empty<PersonalEarningsEstimate>();
        UpdatePersonalEarningsButton();
    }

    private async Task TogglePersonalEarningsAsync()
    {
        if(IsDisposed || Disposing || !Visible || views.SelectedIndex!=4 || PersonalEarningsUnavailable || calendarDownload is not null)return;
        if(personalEarningsEnabled)
        {
            ClearPersonalEarnings();ConfigureCalendarTimer();Reload();return;
        }
        var consent=Loc.IsGreek
            ? "Προσωπική, μη εμπορική χρήση μόνο. Η XOOMAR παρέχει εκτιμήσεις, όχι επιβεβαιωμένες ημερομηνίες. Τα δεδομένα μένουν στη μνήμη και δεν εξάγονται, δεν αποθηκεύονται ούτε διανέμονται από την εφαρμογή. Έως 100 εγγραφές, ενημέρωση ανά ώρα όσο βλέπετε το ημερολόγιο. Όροι: https://xoomar.com/terms. Αποδέχεστε τους περιορισμούς;"
            : "Personal, noncommercial use only. XOOMAR provides estimates, not confirmed dates. Data stays in memory; no export, persistence or redistribution by the app. Up to 100 rows, hourly only while viewing the calendar. Terms: https://xoomar.com/terms. Accept these limits?";
        if(MessageBox.Show(this,consent,"XOOMAR",MessageBoxButtons.YesNo,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        if(IsDisposed || Disposing || !Visible || views.SelectedIndex!=4 || calendarDownload is not null)return;
        personalEarningsEnabled=true;UpdatePersonalEarningsButton();ConfigureCalendarTimer();
        await RefreshPersonalEarningsAsync();
    }

    private async Task RefreshPersonalEarningsAsync()
    {
        if(!personalEarningsEnabled || PersonalEarningsUnavailable || calendarDownload is not null ||
            IsDisposed || Disposing || !Visible || views.SelectedIndex!=4)return;
        if(!personalEarningsBudget.TryReserve(DateTimeOffset.UtcNow))
        {
            summary.Text=Loc.IsGreek?"Ισχύει προσωρινό όριο αιτημάτων XOOMAR για τη διεργασία.":"XOOMAR process-wide request cooldown is active.";
            return;
        }
        using var request=new CancellationTokenSource();
        calendarDownload=request;UpdateCalendarButtons();
        try
        {
            var data=await EconomicCalendar.FetchPersonalEarningsAsync(DateOnly.FromDateTime(DateTime.UtcNow),request.Token);
            if(request.IsCancellationRequested || IsDisposed || Disposing || !Visible || views.SelectedIndex!=4 || !personalEarningsEnabled)return;
            personalEstimates=data;
            Reload();
            summary.Text=Loc.IsGreek?$"XOOMAR: {data.Count} εκτιμήσεις (έως 100), όχι επιβεβαιωμένες · μόνο προσωπική προβολή":$"XOOMAR: {data.Count} estimates (max 100), not confirmed · personal view only";
        }
        catch(OperationCanceledException) when(request.IsCancellationRequested) { }
        catch(HttpRequestException ex) when(EconomicCalendar.IsAccessRefused(ex.StatusCode))
        {
            personalEarningsBudget.Refuse();
            personalEarningsBlocked=true;
            if(!IsDisposed && !Disposing)
            {
                ClearPersonalEarnings();ConfigureCalendarTimer();Reload();
                summary.Text=Loc.IsGreek?"XOOMAR: άρνηση πρόσβασης. Η πηγή σταμάτησε.":"XOOMAR: access refused. Source stopped.";
            }
        }
        catch(Exception ex) when(ex is HttpRequestException or IOException or InvalidDataException or System.Text.Json.JsonException or OperationCanceledException)
        {
            if(!request.IsCancellationRequested && !IsDisposed && !Disposing && Visible && views.SelectedIndex==4)
            {
                personalEstimates=Array.Empty<PersonalEarningsEstimate>();Reload();
                summary.Text=Loc.IsGreek?"Η λήψη εκτιμήσεων απέτυχε. Οι αποθηκευμένες εγγραφές δεν άλλαξαν.":"Estimate fetch failed. Stored calendar unchanged.";
            }
        }
        finally
        {
            calendarDownload=null;
            if(!IsDisposed && !Disposing)UpdateCalendarButtons();
        }
    }

    private void ConfigureCalendarTimer()
    {
        var selected=calendarAuto.SelectedIndex;
        var allowed=(selected is 1 or 3 or 5 && !blsScheduleBlocked) ||
            (selected is 2 or 3 or 5 && !eurostatScheduleBlocked) ||
            (selected is 4 or 5 && !DividendUnavailable) || (personalEarningsEnabled && !PersonalEarningsUnavailable);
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
        if(personalEarningsEnabled && PersonalEarningsUnavailable){ClearPersonalEarnings();Reload();}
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
                await FetchDividendDayAsync(NextAutomaticDividendDay(DateOnly.FromDateTime(DateTime.Today)));
            if(StillSelected() && personalEarningsEnabled && !PersonalEarningsUnavailable)
                await RefreshPersonalEarningsAsync();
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
        summary.Text=Loc.IsGreek?$"Λήψη ημερολογίου {provider}…":$"Downloading {provider} schedule…";
        try
        {
            var update=await EconomicCalendar.FetchUpdateAsync(eurostat,request.Token);
            if(request.IsCancellationRequested || IsDisposed || Disposing || views.SelectedIndex!=4)return;
            var merged=EconomicCalendar.ApplyUpdate(host.Config.EconomicEvents,update);
            SaveCalendar(merged);
            Reload();
            summary.Text=Loc.IsGreek?$"{provider}: {update.Events.Count} ανακοινώσεις · {update.CancelledIds.Count} ακυρώσεις πηγής":$"{provider}: {update.Events.Count} releases · {update.CancelledIds.Count} source cancellations";
        }
        catch(OperationCanceledException) when(request.IsCancellationRequested) { }
        catch(HttpRequestException ex) when(EconomicCalendar.IsAccessRefused(ex.StatusCode))
        {
            if(!IsDisposed && !Disposing)
            {
                BlockScheduleProvider(eurostat);
                if(Visible && views.SelectedIndex==4)
                    summary.Text=Loc.IsGreek?$"{provider}: άρνηση πρόσβασης. Η πηγή σταμάτησε για το παρόν παράθυρο.":$"{provider}: access refused. This source is stopped for the current window.";
            }
        }
        catch(Exception ex) when(ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
        {
            if(!IsDisposed && !Disposing && views.SelectedIndex==4 && !request.IsCancellationRequested)
                summary.Text=Loc.IsGreek?$"Η λήψη {provider} απέτυχε. Το υπάρχον ημερολόγιο διατηρήθηκε.":$"{provider} download failed. Existing calendar retained.";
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
        using var dialog=new Form { Text=Loc.IsGreek?"Δωρεάν μερίσματα — SmarterDividends":"Free dividends — SmarterDividends",
            StartPosition=FormStartPosition.CenterParent, FormBorderStyle=FormBorderStyle.FixedDialog, MaximizeBox=false, MinimizeBox=false,
            ClientSize=new Size(440,180), ShowInTaskbar=false, AutoScaleMode=AutoScaleMode.Dpi, Font=Font,
            BackColor=Theme.Background, ForeColor=Theme.Text };
        using var panel=new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(12), ColumnCount=1, RowCount=4 };
        using var date=new DateTimePicker { Dock=DockStyle.Top, Format=DateTimePickerFormat.Short, MinDate=DateTime.Today.AddDays(-90),
            MaxDate=DateTime.Today.AddDays(90), Value=DateTime.Today, AccessibleName=Loc.IsGreek?"Ημερομηνία αποκοπής":"Ex-dividend date" };
        using var submit=new Button { Text=Loc.IsGreek?"Λήψη":"Fetch", DialogResult=DialogResult.OK, AutoSize=true };
        using var cancel=new Button { Text=Loc.IsGreek?"Ακύρωση":"Cancel", DialogResult=DialogResult.Cancel, AutoSize=true };
        using var buttons=new FlowLayoutPanel { Dock=DockStyle.Fill, AutoSize=true, FlowDirection=FlowDirection.RightToLeft };
        buttons.Controls.AddRange(new Control[]{cancel,submit});
        panel.Controls.Add(new Label { Text=Loc.IsGreek?"Ημερομηνία αποκοπής — τίτλοι εισηγμένοι στις ΗΠΑ":"Ex-dividend date — US-listed securities", AutoSize=true });
        panel.Controls.Add(date);
        panel.Controls.Add(new Label { Text=Loc.IsGreek?"Δωρεάν, χωρίς λογαριασμό ή κλειδί. Πηγή: SmarterDividends.":"Free, no account or key. Source: SmarterDividends.", AutoSize=true });
        panel.Controls.Add(buttons);dialog.Controls.Add(panel);dialog.AcceptButton=submit;dialog.CancelButton=cancel;
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        await FetchDividendDayAsync(DateOnly.FromDateTime(date.Value));
    }

    private async Task FetchDividendDayAsync(DateOnly day)
    {
        if(IsDisposed || Disposing || !Visible || views.SelectedIndex!=4 || calendarDownload is not null || DividendUnavailable)return;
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
                    summary.Text=Loc.IsGreek?"Ισχύει προσωρινό όριο αιτημάτων της πηγής.":"Provider request cooldown is active.";
                    return;
                }
                events=await EconomicCalendar.FetchFreeDividendsAsync(day,request.Token);
                if(request.IsCancellationRequested || IsDisposed || Disposing || !Visible || views.SelectedIndex!=4)return;
                cachedDividendDay=day;cachedDividendAt=DateTimeOffset.UtcNow;cachedDividends=events;
            }
            if(request.IsCancellationRequested || IsDisposed || Disposing || !Visible || views.SelectedIndex!=4)return;
            SaveCalendar(EconomicCalendar.Merge(host.Config.EconomicEvents,events));
            Reload();
            summary.Text=Loc.IsGreek?$"SmarterDividends: {events.Count} δηλωμένες εγγραφές":$"SmarterDividends: {events.Count} declared entries";
        }
        catch(OperationCanceledException) when(request.IsCancellationRequested) { }
        catch(HttpRequestException ex) when(EconomicCalendar.IsAccessRefused(ex.StatusCode))
        {
            dividendBudget.Refuse();
            if(!IsDisposed && !Disposing)BlockDividendProvider();
            if(!request.IsCancellationRequested && !IsDisposed && !Disposing && Visible && views.SelectedIndex==4)
                summary.Text=Loc.IsGreek?"Η πηγή αρνήθηκε πρόσβαση. Η λήψη σταμάτησε για τη συνεδρία.":"Provider refused access. Fetching stopped for the session.";
        }
        catch(Exception ex) when(ex is ArgumentException or IOException or InvalidDataException or HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            if(!request.IsCancellationRequested && !IsDisposed && !Disposing && Visible && views.SelectedIndex==4)
                summary.Text=Loc.IsGreek?"Η δωρεάν λήψη απέτυχε. Οι προηγούμενες εγγραφές διατηρήθηκαν.":"Free fetch failed. Previous entries retained.";
        }
        finally
        {
            calendarDownload=null;
            if(!IsDisposed && !Disposing)UpdateCalendarButtons();
        }
    }

    private void SaveCalendar(List<EconomicEvent> merged)
    {
        var previous=host.Config.EconomicEvents;
        if(previous.SequenceEqual(merged))return;
        host.Config.EconomicEvents=merged;
        if(host.TrySaveConfig())return;
        host.Config.EconomicEvents=previous;
        throw new IOException(Loc.IsGreek?"Η αποθήκευση απέτυχε. Το υπάρχον ημερολόγιο διατηρήθηκε.":"Save failed. Existing calendar retained.");
    }

    private void RefreshCalendarCountries()
    {
        var selected=calendarCountry.SelectedIndex>=0 && calendarCountry.SelectedIndex<calendarCountries.Count?calendarCountries[calendarCountry.SelectedIndex]:"";
        var countries=host.Config.EconomicEvents.Select(x=>x.Country?.Trim()??"")
            .Concat(personalEarningsEnabled && personalEstimates.Count>0?new[]{"US"}:Array.Empty<string>()).Where(x=>x.Length>0)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x).Take(100).ToList();
        calendarCountries.Clear();calendarCountries.Add("");calendarCountries.AddRange(countries);
        updatingCountries=true;
        try {calendarCountry.SetItems(new[]{Loc.IsGreek?"Όλες οι χώρες":"All countries"}.Concat(countries),Math.Max(0,calendarCountries.FindIndex(x=>string.Equals(x,selected,StringComparison.OrdinalIgnoreCase))));}
        finally {updatingCountries=false;}
    }

    // Export path always uses only the stored calendar; estimates have a separate type and
    // are projected exclusively for rendering in the local view.
    private IReadOnlyList<EconomicEvent> SelectedCalendarEvents() => FilterCalendarEvents(host.Config.EconomicEvents);

    private IReadOnlyList<EconomicEvent> DisplayCalendarEvents()
    {
        var entries=host.Config.EconomicEvents.AsEnumerable();
        if(personalEarningsEnabled)
            entries=entries.Concat(personalEstimates.Select(x=>new EconomicEvent(
                "xoomar-personal-"+x.Ticker+"-"+x.EstimatedDate.DayNumber,
                x.Ticker+(Loc.IsGreek?" — ΕΚΤΙΜΗΣΗ αποτελεσμάτων (όχι επιβεβαιωμένη)":" — ESTIMATED earnings (not confirmed)"),
                "US",new DateTimeOffset(x.EstimatedDate.ToDateTime(TimeOnly.MinValue),TimeSpan.Zero),
                "XOOMAR",EconomicCalendar.PersonalEarningsDataset)
                { Category="results",ScheduledDate=x.EstimatedDate }));
        return FilterCalendarEvents(entries);
    }

    private IReadOnlyList<EconomicEvent> FilterCalendarEvents(IEnumerable<EconomicEvent> entries)
    {
        var days=calendarRange.SelectedIndex switch {0=>7,1=>30,3=>30,_=>90};
        var country=calendarCountry.SelectedIndex>=0 && calendarCountry.SelectedIndex<calendarCountries.Count?calendarCountries[calendarCountry.SelectedIndex]:"";
        var category=calendarCategory.SelectedIndex switch {1=>"results",2=>"dividend-ex",3=>"dividend-pay",4=>"macro",5=>"other",_=>null};
        return EconomicCalendar.Select(entries,DateTimeOffset.Now,days,calendarImpact.SelectedIndex,country,calendarRange.SelectedIndex==3,category);
    }

    private void ShowRelatedCalendarNews()
    {
        var index=lines.SelectedIndices.Count>0?lines.SelectedIndices[0]:-1;
        if(views.SelectedIndex!=4||index<0||index>=displayedEvents.Count)return;
        var entry=displayedEvents[index];
        if(entry.Id.StartsWith("xoomar-personal-",StringComparison.Ordinal))
        {
            summary.Text=Loc.IsGreek?"Προσωπική προβολή εκτίμησης XOOMAR· διπλό κλικ για την πηγή.":"Personal XOOMAR estimate view; double-click for the source.";
            return;
        }
        var reports=EconomicCalendar.RelatedNews(entry,host.RecentNews);
        if(reports.Count==0){summary.Text=Loc.IsGreek?"Δεν βρέθηκαν συναφείς τίτλοι στο τοπικό αρχείο.":"No related cached headlines.";return;}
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
            SafeFile.WriteAllText(save.FileName,json?EconomicCalendar.ExportJson(entries):EconomicCalendar.ExportIcs(entries));
            summary.Text=personalEarningsEnabled
                ? (Loc.IsGreek?"Εξήχθησαν μόνο αποθηκευμένα γεγονότα (χωρίς εκτιμήσεις XOOMAR).":"Exported stored events only (no XOOMAR estimates).")
                : save.FileName;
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
        if(disposing){personalEarningsEnabled=false;personalEstimates=Array.Empty<PersonalEarningsEstimate>();calendarDownload?.Cancel();calendarTimer?.Stop();calendarTimer?.Dispose();calendarTimer=null;Theme.Changed-=ApplyLook;}
        base.Dispose(disposing);
    }
}
