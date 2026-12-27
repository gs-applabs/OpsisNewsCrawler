using OpsisNewsCrawler.Core;
using System.ComponentModel;

namespace OpsisNewsCrawler.Windows;

/// <summary>P2 panel using the same Opsis flat components and automatic save behavior.</summary>
public sealed partial class SettingsPanel
{
    private List<TopicWatch> workTopics = new();
    private FlatList topicList = null!;
    private FlatText topicName = null!, topicTerms = null!, topicRegion = null!;
    private Label topicStatus=null!;
    private FlatToggle topicNotify=null!;
    private bool syncingTopicNotify;
    private FlatToggle archiveSuiteActivity = null!;

    private Control BuildP2Insights()
    {
        var page=NewPage(out var flow);
        var card=new FlatCard(Loc.T("settingsR5.topics"));
        var inner=new FlowLayoutPanel { AutoSize=true, FlowDirection=FlowDirection.TopDown, WrapContents=false };
        inner.Controls.Add(Note(Loc.T("settingsR5.topicNote"),720));
        topicList=new FlatList { Width=720, Height=160 };
        topicList.SetShowChecks(true);
        topicList.ItemChecked += (i,yes) =>
        {
            if (loading || i < 0 || i >= workTopics.Count) return;
            workTopics[i].Enabled=yes;
            UpdateTopicNotify();
            MarkDirty();
        };
        transientControls.Add(topicList);
        inner.Controls.Add(topicList);
        topicNotify=new FlatToggle{RowWidth=600,Text=Loc.T("settingsR5.topicNotify"),Enabled=false};
        topicNotify.CheckedChanged+=(_,_) =>
        {
            int i=topicList.SelectedIndex;
            if(loading||syncingTopicNotify||i<0||i>=workTopics.Count)return;
            workTopics[i].Notify=topicNotify.Checked;
            MarkDirty();
        };
        topicList.SelectedIndexChanged+=(_,_)=>UpdateTopicNotify();
        inner.Controls.Add(topicNotify);
        inner.Controls.Add(Note(Loc.T("settingsR5.topicNotifyNote"),700));
        topicName=new FlatText { Width=210 };
        topicTerms=new FlatText { Width=300 };
        topicRegion=new FlatText { Width=150 };
        transientControls.Add(topicName);
        transientControls.Add(topicTerms);
        transientControls.Add(topicRegion);
        topicName.AccessibleName = L("col.name");
        topicTerms.AccessibleName = Loc.T("settingsR5.terms");
        topicRegion.AccessibleName = Loc.T("settingsR5.region");
        inner.Controls.Add(Row(topicName.AccessibleName, topicName, 235));
        inner.Controls.Add(Row(topicTerms.AccessibleName, topicTerms, 235));
        inner.Controls.Add(Row(topicRegion.AccessibleName, topicRegion, 235));
        var add=new FlatButton { Name="addTopic", Text=Loc.T("settingsR5.addTopic") };
        transientControls.Add(add);
        add.Click += (_,_) =>
        {
            var name=topicName.Value.Trim();
            var terms=topicTerms.Value.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                .Where(t=>t.Length>=3).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList();
            if(name.Length==0 || terms.Count==0)
            { topicStatus.Text=Loc.T("settingsR5.requireTopic"); return; }
            if (workTopics.Count >= 50)
            { topicStatus.Text = Loc.T("settingsR5.topicLimit"); return; }
            if (name.Length > 80)
            { topicStatus.Text = Loc.T("settingsR5.nameLimit"); return; }
            workTopics.Add(new TopicWatch{Name=name,Terms=terms,Region=topicRegion.Value.Trim()});
            TopicWatch.EnsureStableIds(workTopics);
            RebuildTopics(); topicList.SelectedIndex = workTopics.Count - 1;
            MarkDirty(); topicName.Value=""; topicTerms.Value=""; topicRegion.Value="";
            topicStatus.Text = Loc.T("settingsR5.topicAdded");
        };
        var remove=new FlatButton { Name="removeTopic", Text=Loc.T("settingsR5.remove") };
        transientControls.Add(remove);
        remove.Click += (_,_) =>
        {
            if(topicList.SelectedIndex < 0 || topicList.SelectedIndex>=workTopics.Count)return;
            var selected = topicList.SelectedIndex;
            workTopics.RemoveAt(selected); RebuildTopics(); MarkDirty();
            if (workTopics.Count > 0) topicList.SelectedIndex = Math.Min(selected, workTopics.Count - 1);
            topicStatus.Text = Loc.T("settingsR5.topicRemoved");
        };
        var action=new FlowLayoutPanel {AutoSize=true,FlowDirection=FlowDirection.LeftToRight,WrapContents=true};
        action.Controls.Add(add); action.Controls.Add(remove); inner.Controls.Add(action);
        topicStatus=new Label {AutoSize=true,Tag="muted"};
        inner.Controls.Add(topicStatus);
        card.Controls.Add(inner); flow.Controls.Add(card);

        var insights=new FlatCard(Loc.T("settingsR5.insights"));
        var insightFlow=new FlowLayoutPanel {AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false};
        insightFlow.Controls.Add(Note(Loc.T("settingsR5.insightNote"),720));
        var open=new FlatButton {Text=L("nav.openIntelligence")};
        transientControls.Add(open);
        open.SetPrimary(true);
        open.Click += (_,_) => {FlushPendingChanges(); using var form=new P2InsightsForm(host);form.ShowDialog(this);};
        insightFlow.Controls.Add(open);
        archiveSuiteActivity = new FlatToggle { RowWidth = 600, Text = L("p2.activity.archive") };
        insightFlow.Controls.Add(archiveSuiteActivity);
        insightFlow.Controls.Add(Note(L("p2.activity.archive.note"), 700));
        insights.Controls.Add(insightFlow); flow.Controls.Add(insights);
        return page;
    }

    private void RefreshExternalTopics()
    {
        if(IsDisposed||Disposing)return;
        var selected=topicList is not null&&topicList.SelectedIndex>=0&&topicList.SelectedIndex<workTopics.Count
            ?workTopics[topicList.SelectedIndex].Id:null;
        var wasLoading=loading;loading=true;
        try
        {
            workTopics=host.Config.TopicWatches.Select(t=>t.Clone()).ToList();
            RebuildTopics();
            if(topicList is not null&&!topicList.IsDisposed)
                topicList.SelectedIndex=workTopics.FindIndex(t=>t.Id==selected);
        }
        finally{loading=wasLoading;}
    }

    private void RebuildTopics()
    {
        if(topicList is null || topicList.IsDisposed)return;
        topicList.ClearRows();
        foreach(var topic in workTopics)
            topicList.AddRow($"{topic.Name}  —  {string.Join(", ",topic.Terms)}  ·  {topic.Region}",topic.Enabled);
        UpdateTopicNotify();
    }

    private void UpdateTopicNotify()
    {
        if(topicNotify is null||topicList is null)return;
        int i=topicList.SelectedIndex;
        syncingTopicNotify=true;
        try
        {
            topicNotify.Enabled=i>=0&&i<workTopics.Count&&workTopics[i].Enabled;
            topicNotify.Checked=i>=0&&i<workTopics.Count&&workTopics[i].Notify;
        }
        finally{syncingTopicNotify=false;}
    }
}
