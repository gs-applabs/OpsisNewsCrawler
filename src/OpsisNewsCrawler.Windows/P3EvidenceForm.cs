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
    private readonly TableLayoutPanel details=new() { Dock=DockStyle.Bottom,Height=150,ColumnCount=2,RowCount=1 };
    private readonly Label left=new() { Dock=DockStyle.Fill,AutoEllipsis=true,Padding=new Padding(8),UseMnemonic=false };
    private readonly Label right=new() { Dock=DockStyle.Fill,AutoEllipsis=true,Padding=new Padding(8),UseMnemonic=false };

    public P3EvidenceForm(StoryCluster cluster) : this(cluster,null) { }

    public P3EvidenceForm(StoryCluster cluster, Func<IReadOnlyList<NewsItem>, bool>? splitReports)
    {
        var review=FactCheckSupport.Review(cluster);
        reports=review.Reports;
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
        foreach(var item in reports)
            reportList.Items.Add(new ListViewItem(new[]{
                item.Source,item.Title,ReportTime(item),
                FactCheckSupport.MentionsRetraction(item)?Loc.T("storyR5.review"):"—"
            }));
        reportList.DoubleClick+=(_,_)=>Open();
        reportList.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){Open();e.Handled=true;}};
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        details.Controls.Add(left,0,0);details.Controls.Add(right,1,0);
        left.Text=Loc.T("storyR5.selectReports");
        reportList.SelectedIndexChanged+=(_,_)=>ShowSelected();
        Controls.Add(reportList);Controls.Add(details);
        if(splitReports is not null)
        {
            var actions=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=Math.Max(48,Font.Height*3),AutoScroll=true,WrapContents=false};
            var split=new FlatButton {Name="story-evidence-split",Text=Loc.T("storyR5.split"),Enabled=false};
            split.Width=Math.Max(180,TextRenderer.MeasureText(split.Text,split.Font).Width+32);
            split.AccessibleName=split.Text;
            reportList.SelectedIndexChanged+=(_,_)=>split.Enabled=reportList.SelectedIndices.Count>0 &&
                reportList.SelectedIndices.Count<cluster.Reports.Count;
            split.Click+=(_,_)=>
            {
                var chosen=reportList.SelectedIndices.Cast<int>().Where(i=>i>=0&&i<reports.Count)
                    .Select(i=>reports[i]).ToArray();
                if(chosen.Length>0 && chosen.Length<cluster.Reports.Count && splitReports(chosen))
                    DialogResult=DialogResult.OK;
            };
            actions.Controls.Add(split);
            Controls.Add(actions);
        }
        Controls.Add(header);
        BackColor=Theme.Background; ForeColor=Theme.Text;
        header.BackColor=Theme.Surface;header.ForeColor=Theme.Text;
        reportList.BackColor=Theme.Surface;reportList.ForeColor=Theme.Text;
        details.BackColor=Theme.Surface;details.ForeColor=Theme.Text;
        left.ForeColor=right.ForeColor=Theme.Text;
    }

    /// <summary>N18: one or two selected reports side by side, only their RSS headline and summary (no full article is copied).</summary>
    private void ShowSelected()
    {
        var chosen=reportList.SelectedIndices.Cast<int>().Where(i=>i>=0&&i<reports.Count).Take(2).ToList();
        left.Text=chosen.Count>0?Describe(reports[chosen[0]]):"";
        right.Text=chosen.Count>1?Describe(reports[chosen[1]]):"";
    }

    private static string ReportTime(NewsItem item) =>
        item.PublishedAt==DateTimeOffset.MinValue?"—":item.PublishedAt.ToLocalTime().ToString("dd/MM HH:mm");

    private static string Describe(NewsItem item)
    {
        var text=item.Summary??"";
        if(text.Length>700)text=text[..700]+"…";
        return item.Source+" · "+ReportTime(item)+"\n"+item.Title+"\n\n"+
            (string.IsNullOrWhiteSpace(text)?(Loc.T("storyR5.noSummary")):text);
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
