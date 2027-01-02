using OpsisNewsCrawler.Core;
using System.ComponentModel;
using System.Diagnostics;

namespace OpsisNewsCrawler.Windows;

/// <summary>Manual review of corroboration and correction indicators; never calls a story "true".</summary>
public sealed class P3EvidenceForm : Form
{
    private readonly ListView reportList=new()
    {
        Dock=DockStyle.Fill,FullRowSelect=true,MultiSelect=true,View=View.Details,
        Name="story-evidence-reports",AccessibleName=Loc.T("storyR5.compare")
    };
    private readonly IReadOnlyList<NewsItem> reports;
    private readonly ClaimEvidence evidence;
    private readonly TableLayoutPanel details=new() { Dock=DockStyle.Bottom,Height=150,ColumnCount=2,RowCount=1 };
    private readonly TextBox left=new() { Name="story-evidence-left",Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,
        ScrollBars=ScrollBars.Vertical,WordWrap=true,Margin=new Padding(8),BorderStyle=BorderStyle.FixedSingle };
    private readonly TextBox right=new() { Name="story-evidence-right",Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,
        ScrollBars=ScrollBars.Vertical,WordWrap=true,Margin=new Padding(8),BorderStyle=BorderStyle.FixedSingle };

    public P3EvidenceForm(StoryCluster cluster) : this(cluster,null) { }

    public P3EvidenceForm(StoryCluster cluster, Func<IReadOnlyList<NewsItem>, bool>? splitReports)
        : this(cluster, splitReports, null) { }

    public P3EvidenceForm(StoryCluster cluster, Func<IReadOnlyList<NewsItem>, bool>? splitReports,
        Func<string, IReadOnlyList<ArticleChange>>? observedChanges)
    {
        var review=FactCheckSupport.Review(cluster);
        evidence=review;reports=review.Reports;
        Text=Loc.T("storyR5.compare")+" · "+Loc.T("app.name");
        StartPosition=FormStartPosition.CenterParent;
        Size=new Size(920,570); MinimumSize=new Size(630,380);
        Font=new Font("Segoe UI",9.5f); AutoScaleMode=AutoScaleMode.Dpi;
        RightToLeft=Loc.IsRtl?RightToLeft.Yes:RightToLeft.No;
        RightToLeftLayout=Loc.IsRtl;
        reportList.RightToLeftLayout=Loc.IsRtl;
        var header=new Label {Dock=DockStyle.Top,Height=72,AutoEllipsis=true,
            Text=cluster.Headline+"\n"+
                 Loc.T("storyR5.evidenceCaution",review.PublisherGroups)};
        reportList.Columns.Add(Loc.T("mood.col.source"),180);
        reportList.Columns.Add(Loc.T("mood.col.headline"),480);
        reportList.Columns.Add(Loc.T("hazard.detail.time"),120);
        reportList.Columns.Add(Loc.T("storyR5.correction"),100);
        var groups=new Dictionary<int,ListViewGroup>();
        reportList.ShowGroups=true;
        foreach(var node in review.Publishers)
        {
            var group=new ListViewGroup((node.Publisher.Length==0?"—":node.Publisher)+" · "+node.ReportIndices.Count);
            reportList.Groups.Add(group);
            foreach(int i in node.ReportIndices)groups.Add(i,group);
        }
        for(int i=0;i<reports.Count;i++)
        {
            var item=reports[i];
            var row=new ListViewItem(new[]{
                item.Source,item.Title,ReportTime(item),
                FactCheckSupport.MentionsRetraction(item)?Loc.T("storyR5.review"):"—"
            }){Tag=i,Group=groups[i]};
            reportList.Items.Add(row);
        }
        // A compact publisher distribution uses actual admitted counts.
        // Origin controls select only the admitted reports behind that hint.
        var publisherPlot=new FlowLayoutPanel{Dock=DockStyle.Top,Height=Math.Max(80,Font.Height*5),
            AutoScroll=true,WrapContents=false,Padding=new Padding(6),Name="story-evidence-publishers",
            AccessibleName=Loc.T("mood.col.source")};
        foreach(var node in review.Publishers)
        {
            var card=new Panel{Width=150,Height=Math.Max(52,Font.Height*4),Margin=new Padding(3),Tag=node.Publisher};
            var label=new Button{Dock=DockStyle.Top,Height=Font.Height+13,AutoEllipsis=true,
                Text=(node.Publisher.Length==0?"—":node.Publisher)+" · "+node.ReportIndices.Count,UseMnemonic=false,
                Name="story-evidence-publisher-select",TabStop=true,FlatStyle=FlatStyle.System};
            label.AccessibleName=label.Text;
            var bar=new ProgressBar{Dock=DockStyle.Top,Height=8,Minimum=0,Maximum=Math.Max(1,reports.Count),
                Value=node.ReportIndices.Count,AccessibleName=label.Text};
            card.Controls.Add(bar);card.Controls.Add(label);
            void SelectGroup()
            {
                if(node.ReportIndices.Count==0)return;
                SelectOrigin(node.ReportIndices);
            }
            card.Click+=(_,_)=>SelectGroup();label.Click+=(_,_)=>SelectGroup();bar.Click+=(_,_)=>SelectGroup();
            publisherPlot.Controls.Add(card);
        }
        // Use the existing localized common-origin hints, not a second
        // attribution algorithm. The native buttons also support keyboard use.
        foreach(var origin in review.OriginHints)
        {
            var title=origin.Agency is {} agency?Loc.T("intelDetail.origin",agency):Loc.T("intelDetail.same");
            var label=new Button{Width=Math.Max(150,Math.Min(360,TextRenderer.MeasureText(title,Font).Width+38)),
                Height=Math.Max(42,Font.Height*3),AutoEllipsis=true,UseMnemonic=false,
                Text=title+" · "+origin.ReportIndices.Count,Name="story-evidence-origin-select",
                TabStop=true,FlatStyle=FlatStyle.System,Margin=new Padding(3)};
            label.AccessibleName=label.Text;
            label.Click+=(_,_)=>SelectOrigin(origin.ReportIndices);
            publisherPlot.Controls.Add(label);
        }
        reportList.DoubleClick+=(_,_)=>Open();
        reportList.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){Open();e.Handled=true;}};
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        details.Controls.Add(left,0,0);details.Controls.Add(right,1,0);
        left.AccessibleName=Loc.T("storyR5.compare")+" 1";right.AccessibleName=Loc.T("storyR5.compare")+" 2";
        right.Visible=false;details.SetColumnSpan(left,2);
        left.Text=Loc.T("storyR5.selectReports");
        void Fit()
        {
            details.Height=Math.Clamp(ClientSize.Height*38/100,100,Math.Max(100,ClientSize.Height-180));
            int width=Math.Max(200,reportList.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4);
            int source=Math.Max(95,width*19/100),time=Math.Max(96,width*17/100),correction=Math.Max(80,width*14/100);
            reportList.Columns[0].Width=source;reportList.Columns[2].Width=time;reportList.Columns[3].Width=correction;
            reportList.Columns[1].Width=Math.Max(140,width-source-time-correction);
        }
        reportList.ClientSizeChanged+=(_,_)=>Fit();
        Shown+=(_,_)=>Fit();
        reportList.SelectedIndexChanged+=(_,_)=>ShowSelected();
        Controls.Add(reportList);Controls.Add(details);
        if(splitReports is not null || observedChanges is not null)
        {
            var actions=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=Math.Max(48,Font.Height*3),AutoScroll=true,WrapContents=false};
            if(splitReports is not null)
            {
            var split=new FlatButton {Name="story-evidence-split",Text=Loc.T("storyR5.split"),Enabled=false};
            split.Width=Math.Max(180,TextRenderer.MeasureText(split.Text,split.Font).Width+32);
            split.AccessibleName=split.Text;
            reportList.SelectedIndexChanged+=(_,_)=>split.Enabled=StoryGrouping.CanSplit(cluster,SelectedReports());
            split.Click+=(_,_)=>
            {
                var chosen=SelectedReports();
                if(StoryGrouping.CanSplit(cluster,chosen) && splitReports(chosen))
                    DialogResult=DialogResult.OK;
            };
            actions.Controls.Add(split);
            }
            if(observedChanges is not null)
            {
                var versions=new FlatButton {Name="story-evidence-versions",Text=Loc.T("analyticsR5.changes"),Enabled=false};
                versions.AccessibleName=versions.Text;
                versions.Width=Math.Max(180,TextRenderer.MeasureText(versions.Text,versions.Font).Width+32);
                IReadOnlyList<ArticleChange> selectedChanges=Array.Empty<ArticleChange>();
                void UpdateVersions()
                {
                    var i=reportList.SelectedIndices.Count==1?reportList.SelectedIndices[0]:-1;
                    selectedChanges=i>=0&&i<reports.Count
                        ?AdmittedChanges(reports[i].Url,observedChanges(reports[i].Url)):Array.Empty<ArticleChange>();
                    versions.Enabled=selectedChanges.Count>0;
                    versions.AccessibleDescription=selectedChanges.Count>0
                        ? Loc.T("analyticsDetail.changesNote")+" ("+selectedChanges.Count+")"
                        : Loc.T("analyticsR5.noChange");
                }
                reportList.SelectedIndexChanged+=(_,_)=>UpdateVersions();
                versions.Click+=(_,_)=>
                {
                    UpdateVersions();
                    if(selectedChanges.Count==0)return;
                    using var history=CreateVersionHistory(selectedChanges);
                    history.ShowDialog(this);
                };
                actions.Controls.Add(versions);
            }
            Controls.Add(actions);
        }
        Controls.Add(publisherPlot);
        Controls.Add(header);
        BackColor=Theme.Background; ForeColor=Theme.Text;
        header.BackColor=Theme.Surface;header.ForeColor=Theme.Text;
        reportList.BackColor=Theme.Surface;reportList.ForeColor=Theme.Text;
        details.BackColor=Theme.Surface;details.ForeColor=Theme.Text;
        publisherPlot.BackColor=Theme.Surface;publisherPlot.ForeColor=Theme.Text;
        left.ForeColor=right.ForeColor=Theme.Text;
        left.BackColor=right.BackColor=Theme.Surface;
        if(SystemInformation.HighContrast)
        {
            BackColor=header.BackColor=reportList.BackColor=details.BackColor=left.BackColor=right.BackColor=SystemColors.Window;
            ForeColor=header.ForeColor=reportList.ForeColor=details.ForeColor=left.ForeColor=right.ForeColor=SystemColors.WindowText;
            publisherPlot.BackColor=SystemColors.Window;publisherPlot.ForeColor=SystemColors.WindowText;
        }
    }

    internal static IReadOnlyList<ArticleChange> AdmittedChanges(string url,IEnumerable<ArticleChange> changes)
    {
        if(!NetGuard.IsPublicHttpUrl(url))return Array.Empty<ArticleChange>();
        var key=ReadLaterStore.ArticleKey(url);
        return changes.Where(c=>NetGuard.IsPublicHttpUrl(c.Url)&&ReadLaterStore.ArticleKey(c.Url)==key&&
                !string.IsNullOrWhiteSpace(c.OldTitle)&&!string.IsNullOrWhiteSpace(c.NewTitle)&&
                (c.SummaryChanged||!string.Equals(c.OldTitle,c.NewTitle,StringComparison.Ordinal)))
            .Distinct().OrderByDescending(c=>c.SeenAt).Take(NewsArchive.MaxChanges).ToArray();
    }

    internal Form CreateVersionHistory(IReadOnlyList<ArticleChange> changes)
    {
        var hc=SystemInformation.HighContrast;
        var back=hc?SystemColors.Window:Theme.Surface;
        var ink=hc?SystemColors.WindowText:Theme.Text;
        var history=new Form{Text=Loc.T("analyticsR5.changes"),StartPosition=FormStartPosition.CenterParent,
            Size=new Size(850,540),MinimumSize=new Size(480,340),AutoScaleMode=AutoScaleMode.Dpi,
            RightToLeft=RightToLeft,RightToLeftLayout=RightToLeftLayout,Font=Font,BackColor=back,ForeColor=ink};
        var list=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,
            HideSelection=false,Name="story-evidence-version-history",AccessibleName=Loc.T("analyticsR5.changes"),
            RightToLeftLayout=Loc.IsRtl,BackColor=back,ForeColor=ink};
        list.Columns.Add(Loc.T("hazard.detail.time"),160);
        list.Columns.Add(Loc.T("mood.col.headline"),420);
        list.Columns.Add(Loc.T("storyR5.correction"),100);
        foreach(var change in changes)
            list.Items.Add(new ListViewItem(new[]{change.SeenAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm zzz"),
                change.NewTitle,Loc.T("storyR5.review")}){Tag=change});
        var caution=new Label{Dock=DockStyle.Top,Height=Math.Max(54,Font.Height*3),Padding=new Padding(8),
            Text=Loc.T("analyticsDetail.changesNote")};
        var detail=new TableLayoutPanel{Dock=DockStyle.Bottom,Height=150,ColumnCount=2,RowCount=1,Padding=new Padding(6)};
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        TextBox Panel(string name)=>new(){Name=name,Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,
            ScrollBars=ScrollBars.Vertical,WordWrap=true,BackColor=back,ForeColor=ink,Margin=new Padding(5),
            AccessibleName=Loc.T("mood.col.headline")};
        var before=Panel("story-version-before");var after=Panel("story-version-after");
        before.AccessibleName=Loc.T("analyticsDetail.was","","").Trim(' ',':','·');
        after.AccessibleName=Loc.T("mood.col.headline");
        detail.Controls.Add(before,0,0);detail.Controls.Add(after,1,0);
        void ShowVersion()
        {
            var change=list.SelectedItems.Count==1?list.SelectedItems[0].Tag as ArticleChange:null;
            before.Text=change is null?"":Loc.T("analyticsDetail.was",change.OldTitle,change.SeenAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm zzz"));
            after.Text=change is null?"":change.NewTitle;
            if(change is {SummaryChanged:true})after.Text+=Environment.NewLine+Environment.NewLine+Loc.T("analyticsDetail.changesNote");
            before.SelectionStart=after.SelectionStart=0;
        }
        void Fit()
        {
            int width=Math.Max(240,list.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4);
            list.Columns[0].Width=Math.Max(140,width*28/100);
            list.Columns[2].Width=Math.Max(90,width*18/100);
            list.Columns[1].Width=Math.Max(120,width-list.Columns[0].Width-list.Columns[2].Width);
            detail.Height=Math.Max(105,history.ClientSize.Height/3);
        }
        list.SelectedIndexChanged+=(_,_)=>ShowVersion();
        list.ClientSizeChanged+=(_,_)=>Fit();
        history.Controls.Add(list);history.Controls.Add(detail);history.Controls.Add(caution);
        history.Shown+=(_,_)=>{Fit();if(list.Items.Count>0){list.Items[0].Selected=true;list.Items[0].Focused=true;}ShowVersion();};
        return history;
    }

    private NewsItem[] SelectedReports() => reportList.SelectedIndices.Cast<int>()
        .Where(i=>i>=0&&i<reports.Count).Select(i=>reports[i]).ToArray();

    private void SelectOrigin(IReadOnlyList<int> indices)
    {
        var admitted=indices.Where(i=>i>=0&&i<reports.Count).Distinct().ToArray();
        if(admitted.Length==0)return;
        reportList.BeginUpdate();
        try
        {
            reportList.SelectedIndices.Clear();
            foreach(var index in admitted)reportList.Items[index].Selected=true;
            reportList.Items[admitted[0]].Focused=true;
            reportList.Items[admitted[0]].EnsureVisible();
        }
        finally{reportList.EndUpdate();}
        reportList.Focus();
    }

    /// <summary>N18: one or two selected reports side by side, only their RSS headline and summary (no full article is copied).</summary>
    private void ShowSelected()
    {
        var chosen=reportList.SelectedIndices.Cast<int>().Where(i=>i>=0&&i<reports.Count).Take(2).ToList();
        details.SuspendLayout();
        try
        {
            right.Visible=false;
            details.SetColumnSpan(left,chosen.Count>1?1:2);
            left.Text=chosen.Count>0?Describe(chosen[0]):Loc.T("storyR5.selectReports");
            right.Text=chosen.Count>1?Describe(chosen[1]):"";
            left.SelectionStart=right.SelectionStart=0;
            right.Visible=chosen.Count>1;
        }
        finally{details.ResumeLayout(true);}
    }

    private static string ReportTime(NewsItem item) =>
        item.PublishedAt==DateTimeOffset.MinValue?"—":item.PublishedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    private string Describe(int index)
    {
        var item=reports[index];
        var hints=evidence.OriginHints.Where(h=>h.ReportIndices.Contains(index)).Select(h=>
            (h.Agency is {} agency?Loc.T("intelDetail.origin",agency):Loc.T("intelDetail.same"))+
            " · "+h.ReportIndices.Count).ToArray();
        var origin=hints.Length==0?"":"\n\n"+string.Join("\n",hints);
        var text=item.Summary??"";
        if(text.Length>700)text=text[..700]+"…";
        return item.Source+" · "+ReportTime(item)+"\n"+item.Title+"\n\n"+
            (string.IsNullOrWhiteSpace(text)?(Loc.T("storyR5.noSummary")):text)+origin;
    }

    private void Open()
    {
        var index=reportList.SelectedIndices.Count>0?reportList.SelectedIndices[0]:-1;
        if(index<0||index>=reports.Count)return;
        var url=reports[index].Url;
        if(!NetGuard.IsPublicHttpUrl(url))return;
        try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
        catch(Exception e) when(e is InvalidOperationException or Win32Exception){}
    }
}
