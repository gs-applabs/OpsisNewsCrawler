using OpsisNewsCrawler.Core;
using System.ComponentModel;

namespace OpsisNewsCrawler.Windows;

/// <summary>P0 extracted ReadLater settings pages. Shares the existing instance fields and theme infrastructure.</summary>
public sealed partial class SettingsPanel
{
    private TextBox? laterSearch;
    private ComboBox? laterSort;
    private ComboBox? laterSource, laterAge;
    private string[] laterSourceNames = Array.Empty<string>();
    private bool updatingLaterFilters;
    private Control BuildReadLater()
    {
        var page = NewPage(out var flow);
        flow.Controls.Add(Note(L("note.readLater"), 700));
        var card = new FlatCard(L("tab.readLater"));
        var inner = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var filters = new FlowLayoutPanel { AutoSize=true, WrapContents=true, MaximumSize=new Size(740,0) };
        laterSearch = new TextBox { Width=285, MaxLength=200, PlaceholderText=Loc.T("saved.search"),
            AccessibleName=Loc.T("saved.searchA11y") };
        laterSort = new ComboBox { Width=185, DropDownStyle=ComboBoxStyle.DropDownList,
            AccessibleName=Loc.T("saved.sort") };
        laterSort.Items.AddRange(new object[]{Loc.T("saved.newest"),Loc.T("saved.oldest"),Loc.T("saved.bySource"),Loc.T("saved.byTitle")});
        laterSort.SelectedIndex=0;
        filters.Controls.Add(laterSearch);filters.Controls.Add(laterSort);
        laterSource = new ComboBox { Width=230, DropDownWidth=360, MaxDropDownItems=12, IntegralHeight=true, DropDownStyle=ComboBoxStyle.DropDownList,
            AccessibleName=Loc.T("saved.sourceFilter") };
        laterSourceNames=Array.Empty<string>();
        laterSource.Items.Add(Loc.T("saved.allSources"));laterSource.SelectedIndex=0;
        laterAge = new ComboBox { Width=200, DropDownStyle=ComboBoxStyle.DropDownList,
            AccessibleName=Loc.T("saved.savedDate") };
        laterAge.Items.AddRange(new object[]{Loc.T("saved.allDates"),Loc.T("saved.last7"),Loc.T("saved.last30")});
        laterAge.SelectedIndex=0;
        filters.SetFlowBreak(laterSort,true);
        filters.Controls.Add(laterSource);filters.Controls.Add(laterAge);
        var clear = new FlatButton { Text=Loc.T("saved.clear"), AccessibleName=Loc.T("saved.reset") };
        clear.Click+=(_,_)=>{
            updatingLaterFilters=true;
            try {laterSearch.Clear();laterSort.SelectedIndex=0;laterSource.SelectedIndex=0;laterAge.SelectedIndex=0;}
            finally {updatingLaterFilters=false;}
            RefreshReadLater();
        };filters.Controls.Add(clear);
        filters.Margin = new Padding(3, 6, 3, 10);
        inner.Controls.Add(filters);
        laterStatus = new Label { AutoSize = true, AccessibleRole = AccessibleRole.StatusBar, MaximumSize = new Size(740, 0), Margin = new Padding(3, 0, 3, 8) };
        inner.Controls.Add(laterStatus);
        laterList = new FlatList { Width = 740, Height = 320, Margin = new Padding(3, 0, 3, 8), AccessibleName = L("tab.readLater") };
        laterList.SetShowChecks(true);
        inner.Controls.Add(laterList);
        var open = new FlatButton { Text = L("btn.open") };
        var remove = new FlatButton { Text = L("btn.removeFeed") };
        var all = new FlatButton { Text = L("btn.selectAll") };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, MaximumSize = new Size(740, 0), Margin = new Padding(0, 6, 0, 0) };
        buttons.Controls.Add(open);
        buttons.Controls.Add(remove);
        buttons.Controls.Add(all);
        var none = new FlatButton { Text=Loc.T("saved.deselect") };
        none.Click+=(_,_)=>{for(int i=0;i<laterShown.Count;i++)laterList.SetChecked(i,false);};
        var copy = new FlatButton { Text=Loc.T("saved.copy") };
        copy.Click+=(_,_)=>{
            string value=ReadLaterStore.CopyText(CheckedLater());
            if(value.Length==0){laterStatus.Text=Loc.T("saved.noLinks");return;}
            try{Clipboard.SetText(value);laterStatus.Text=Loc.T("saved.copied");}
            catch(System.Runtime.InteropServices.ExternalException){laterStatus.Text=Loc.T("saved.clipboard");}
        };
        var reload = new FlatButton { Text=Loc.T("saved.reload") };
        reload.Click+=(_,_)=>{
            if(host.ReadLater.TryReload()){
                RefreshReadLater();
                laterStatus.Text=Loc.T("saved.synced");
            } else laterStatus.Text=Loc.T("saved.reloadFailed");
        };
        buttons.Controls.Add(none);buttons.Controls.Add(copy);buttons.Controls.Add(reload);
        var actionHeading = new Label
        {
            AutoSize = true, MaximumSize = new Size(740, 0), Margin = new Padding(3, 10, 3, 4),
            Text = Loc.T("saved.actions")
        };
        inner.Controls.Add(actionHeading);
        inner.Controls.Add(buttons);
        var backupButtons = new FlowLayoutPanel { AutoSize=true, WrapContents=true, MaximumSize=new Size(740,0) };
        var exportBackup = new FlatButton { Text=Loc.T("saved.backup") };
        var importBackup = new FlatButton { Text=Loc.T("saved.import") };
        exportBackup.Click+=(_,_)=>{
            using var dialog = new SaveFileDialog { Filter="JSON (*.json)|*.json", FileName="read-later-backup.json", AddExtension=true, DefaultExt="json", OverwritePrompt=true };
            if(dialog.ShowDialog()!=DialogResult.OK)return;
            try {
                host.ReadLater.ExportBackup(dialog.FileName);
                laterStatus.Text=Loc.T("saved.backupSaved");
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or NotSupportedException) {
                laterStatus.Text=Loc.T("saved.backupFailed");
            }
        };
        importBackup.Click+=(_,_)=>{
            using var dialog = new OpenFileDialog { Filter="JSON (*.json)|*.json", CheckFileExists=true, Multiselect=false };
            if(dialog.ShowDialog()!=DialogResult.OK)return;
            try {
                var rows=ReadLaterStore.ReadBackup(dialog.FileName);
                if(MessageBox.Show(Loc.T("saved.mergeConfirm", rows.Count), L("tab.readLater"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question)!=DialogResult.Yes)return;
                var result=host.ReadLater.MergeBackup(rows);
                laterStatus.Text=Loc.T("saved.mergeResult", result.Added, result.Duplicates, result.CapacitySkipped);
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or NotSupportedException) {
                laterStatus.Text=Loc.T("saved.importFailed");
            }
        };
        var exportSelected = new FlatButton { Text=Loc.T("saved.backupSelected") };
        exportSelected.Click+=(_,_)=>{
            var selected=CheckedLater();
            if(selected.Count==0){laterStatus.Text=Loc.T("saved.noArticles");return;}
            using var dialog = new SaveFileDialog { Filter="JSON (*.json)|*.json", FileName="read-later-selection.json", AddExtension=true, DefaultExt="json", OverwritePrompt=true };
            if(dialog.ShowDialog()!=DialogResult.OK)return;
            try {
                host.ReadLater.ExportBackup(dialog.FileName,selected);
                laterStatus.Text=Loc.T("saved.saved", selected.Count);
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or NotSupportedException) {
                laterStatus.Text=Loc.T("saved.backupFailed");
            }
        };
        var bookmarks = new FlatButton { Text=Loc.T("saved.exportBookmarks") };
        bookmarks.Click+=(_,_)=>{
            var selected=CheckedLater();
            if(selected.Count==0){laterStatus.Text=Loc.T("saved.selectExport");return;}
            using var dialog = new SaveFileDialog { Filter="HTML (*.html)|*.html", FileName="opsis-news-bookmarks.html", AddExtension=true, DefaultExt="html", OverwritePrompt=true };
            if(dialog.ShowDialog()!=DialogResult.OK)return;
            try {
                host.ReadLater.ExportBookmarks(dialog.FileName,selected);
                laterStatus.Text=Loc.T("saved.exported", selected.Count);
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
                laterStatus.Text=Loc.T("saved.exportFailed");
            }
        };
        backupButtons.Controls.Add(exportBackup);backupButtons.Controls.Add(exportSelected);backupButtons.Controls.Add(importBackup);backupButtons.Controls.Add(bookmarks);
        var archiveHeading = new Label
        {
            AutoSize = true, MaximumSize = new Size(740, 0), Margin = new Padding(3, 12, 3, 4),
            Text = Loc.T("saved.archive")
        };
        backupButtons.AccessibleName = archiveHeading.Text;
        buttons.AccessibleName = actionHeading.Text;
        filters.AccessibleName = Loc.T("saved.filters");
        inner.Controls.Add(archiveHeading);
        inner.Controls.Add(backupButtons);



        card.Controls.Add(inner);
        flow.Controls.Add(card);

        open.Click += (_, _) =>
        {
            foreach (var a in CheckedLater().Take(20)) OpenInBrowser(a.Url);
        };
        remove.Click += (_, _) =>
        {
            var selected = CheckedLater();
            if(selected.Count==0)return;
            if(MessageBox.Show(Loc.T("saved.removeConfirm", selected.Count),
                L("tab.readLater"),MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            if(!host.ReadLater.TryRemove(selected.Select(a=>a.Url)))
                laterStatus.Text=Loc.T("saved.removeFailed");
        };
        all.Click += (_, _) =>
        {
            for (var i = 0; i < laterShown.Count; i++) laterList.SetChecked(i, true);
        };
        // Populate only on demand; saved articles remain available in the existing store.
        laterShown = new();
        laterSearch.TextChanged+=(_,_)=>RefreshReadLater();
        laterSort.SelectedIndexChanged+=(_,_)=>RefreshReadLater();
        laterSource.SelectedIndexChanged+=(_,_)=>RefreshReadLater();
        laterAge.SelectedIndexChanged+=(_,_)=>RefreshReadLater();
        return page;
    }

    private List<SavedArticle> CheckedLater() =>
        laterShown.Where((_, i) => laterList.GetChecked(i)).ToList();

    private void OnReadLaterChanged()
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(RefreshReadLater)); }
            catch (InvalidOperationException) when (IsDisposed || Disposing || !IsHandleCreated) { }
        }
        else RefreshReadLater();
    }

    private void RefreshReadLater()
    {
        if (updatingLaterFilters || IsDisposed || Disposing || !PageVisible("readLater") || laterList is null || laterList.IsDisposed) return;
        var items=host.ReadLater.Items;
        string? selectedSource=laterSource is {SelectedIndex: >0} && laterSource.SelectedIndex<=laterSourceNames.Length
            ?laterSourceNames[laterSource.SelectedIndex-1]:null;
        var sources=items.Select(a=>a.Source).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(a=>a,StringComparer.CurrentCultureIgnoreCase).ToArray();
        if(laterSource is not null && !laterSourceNames.SequenceEqual(sources,StringComparer.OrdinalIgnoreCase)){
            updatingLaterFilters=true;
            try {
                laterSourceNames=sources;laterSource.Items.Clear();laterSource.Items.Add(Loc.T("saved.allSources"));
                laterSource.Items.AddRange(sources.Select(s=>(object)(string.IsNullOrEmpty(s)?Loc.T("saved.noSource"):s)).ToArray());
                int match=Array.FindIndex(sources,s=>string.Equals(s,selectedSource,StringComparison.OrdinalIgnoreCase));
                laterSource.SelectedIndex=match+1;
                if(match<0)selectedSource=null;
            } finally {updatingLaterFilters=false;}
        }
        var now=DateTimeOffset.UtcNow;
        DateTimeOffset? since=laterAge?.SelectedIndex switch {1=>now.AddDays(-7),2=>now.AddDays(-30),_=>null};
        var next = ReadLaterStore.Query(items,laterSearch?.Text??"",laterSort?.SelectedIndex??0,selectedSource,since).ToList();
        if (laterShown.SequenceEqual(next) && !string.IsNullOrEmpty(laterStatus.Text)) return;
        var checkedUrls = CheckedLater().Select(a => ReadLaterStore.ArticleKey(a.Url)).ToHashSet(StringComparer.Ordinal);
        laterShown = next;
        laterList.ClearRows();
        foreach (var a in laterShown)
            laterList.AddRow($"{a.Source}  —  {a.Title}", checkedUrls.Contains(ReadLaterStore.ArticleKey(a.Url)));
        laterStatus.Text = host.ReadLater.Items.Count == 0 ? L("msg.readLaterEmpty") :
            Loc.T("saved.count", laterShown.Count, host.ReadLater.Items.Count);
    }

    /// <summary>Opens a saved article in the browser (http/https only).</summary>
}
