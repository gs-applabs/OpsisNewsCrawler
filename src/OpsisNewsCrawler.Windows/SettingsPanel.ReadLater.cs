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
        laterSearch = new TextBox { Width=285, MaxLength=200, PlaceholderText=Loc.Pick("Αναζήτηση τίτλου, πηγής ή URL","Search title, source or URL"),
            AccessibleName=Loc.Pick("Αναζήτηση αποθηκευμένων ειδήσεων","Search saved articles") };
        laterSort = new ComboBox { Width=185, DropDownStyle=ComboBoxStyle.DropDownList,
            AccessibleName=Loc.Pick("Ταξινόμηση","Sort order") };
        laterSort.Items.AddRange(new object[]{Loc.Pick("Νεότερα πρώτα","Newest first"),Loc.Pick("Παλαιότερα πρώτα","Oldest first"),Loc.Pick("Κατά πηγή","By source"),Loc.Pick("Κατά τίτλο","By title")});
        laterSort.SelectedIndex=0;
        filters.Controls.Add(laterSearch);filters.Controls.Add(laterSort);
        laterSource = new ComboBox { Width=230, DropDownWidth=360, MaxDropDownItems=12, IntegralHeight=true, DropDownStyle=ComboBoxStyle.DropDownList,
            AccessibleName=Loc.Pick("Φίλτρο πηγής","Source filter") };
        laterSourceNames=Array.Empty<string>();
        laterSource.Items.Add(Loc.Pick("Όλες οι πηγές","All sources"));laterSource.SelectedIndex=0;
        laterAge = new ComboBox { Width=200, DropDownStyle=ComboBoxStyle.DropDownList,
            AccessibleName=Loc.Pick("Ημερομηνία αποθήκευσης","Saved date filter") };
        laterAge.Items.AddRange(new object[]{Loc.Pick("Όλες οι ημερομηνίες","All dates"),Loc.Pick("Τελευταίες 7 ημέρες","Last 7 days"),Loc.Pick("Τελευταίες 30 ημέρες","Last 30 days")});
        laterAge.SelectedIndex=0;
        filters.SetFlowBreak(laterSort,true);
        filters.Controls.Add(laterSource);filters.Controls.Add(laterAge);
        var clear = new FlatButton { Text=Loc.Pick("Καθαρισμός","Clear"), AccessibleName=Loc.Pick("Επαναφορά όλων των φίλτρων","Reset all filters") };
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
        var none = new FlatButton { Text=Loc.Pick("Αποεπιλογή όλων","Deselect all") };
        none.Click+=(_,_)=>{for(int i=0;i<laterShown.Count;i++)laterList.SetChecked(i,false);};
        var copy = new FlatButton { Text=Loc.Pick("Αντιγραφή επιλεγμένων","Copy selected") };
        copy.Click+=(_,_)=>{
            string value=ReadLaterStore.CopyText(CheckedLater());
            if(value.Length==0){laterStatus.Text=Loc.Pick("Δεν επιλέχθηκαν έγκυροι σύνδεσμοι.","No valid links selected.");return;}
            try{Clipboard.SetText(value);laterStatus.Text=Loc.Pick("Αντιγράφηκαν οι επιλεγμένες ειδήσεις.","Selected articles copied.");}
            catch(System.Runtime.InteropServices.ExternalException){laterStatus.Text=Loc.Pick("Το πρόχειρο δεν είναι διαθέσιμο.","Clipboard unavailable.");}
        };
        var reload = new FlatButton { Text=Loc.Pick("Ανανέωση από δίσκο","Reload from disk") };
        reload.Click+=(_,_)=>{
            if(host.ReadLater.TryReload()){
                RefreshReadLater();
                laterStatus.Text=Loc.Pick("Η λίστα συγχρονίστηκε με την αποθηκευμένη έκδοση.","List synchronized with saved version.");
            } else laterStatus.Text=Loc.Pick("Η ανάγνωση απέτυχε. Η υπάρχουσα λίστα διατηρήθηκε.","Reload failed. Existing list preserved.");
        };
        buttons.Controls.Add(none);buttons.Controls.Add(copy);buttons.Controls.Add(reload);
        var actionHeading = new Label
        {
            AutoSize = true, MaximumSize = new Size(740, 0), Margin = new Padding(3, 10, 3, 4),
            Text = Loc.Pick("Ενέργειες επιλεγμένων άρθρων", "Selected article actions")
        };
        inner.Controls.Add(actionHeading);
        inner.Controls.Add(buttons);
        var backupButtons = new FlowLayoutPanel { AutoSize=true, WrapContents=true, MaximumSize=new Size(740,0) };
        var exportBackup = new FlatButton { Text=Loc.Pick("Αντίγραφο ασφαλείας JSON","Backup all (JSON)") };
        var importBackup = new FlatButton { Text=Loc.Pick("Εισαγωγή αντιγράφου","Import backup") };
        exportBackup.Click+=(_,_)=>{
            using var dialog = new SaveFileDialog { Filter="JSON (*.json)|*.json", FileName="read-later-backup.json", AddExtension=true, DefaultExt="json", OverwritePrompt=true };
            if(dialog.ShowDialog()!=DialogResult.OK)return;
            try {
                host.ReadLater.ExportBackup(dialog.FileName);
                laterStatus.Text=Loc.Pick("Το αντίγραφο ασφαλείας αποθηκεύτηκε.","Backup saved.");
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or NotSupportedException) {
                laterStatus.Text=Loc.Pick("Αποτυχία αποθήκευσης αντιγράφου.","Could not save backup.");
            }
        };
        importBackup.Click+=(_,_)=>{
            using var dialog = new OpenFileDialog { Filter="JSON (*.json)|*.json", CheckFileExists=true, Multiselect=false };
            if(dialog.ShowDialog()!=DialogResult.OK)return;
            try {
                var rows=ReadLaterStore.ReadBackup(dialog.FileName);
                if(MessageBox.Show(Loc.Pick($"Εισαγωγή {rows.Count} άρθρων χωρίς διαγραφή των υπαρχόντων;",
                    $"Merge {rows.Count} articles without deleting existing ones?"), L("tab.readLater"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question)!=DialogResult.Yes)return;
                var result=host.ReadLater.MergeBackup(rows);
                laterStatus.Text=Loc.Pick($"Προστέθηκαν {result.Added}, διπλότυπα {result.Duplicates}, εκτός ορίου {result.CapacitySkipped}.",
                    $"Added {result.Added}, duplicates {result.Duplicates}, over capacity {result.CapacitySkipped}.");
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or NotSupportedException) {
                laterStatus.Text=Loc.Pick("Το αντίγραφο δεν εισήχθη. Η υπάρχουσα λίστα διατηρήθηκε.","Backup not imported. Existing list preserved.");
            }
        };
        var exportSelected = new FlatButton { Text=Loc.Pick("Αντίγραφο επιλεγμένων JSON","Backup selected (JSON)") };
        exportSelected.Click+=(_,_)=>{
            var selected=CheckedLater();
            if(selected.Count==0){laterStatus.Text=Loc.Pick("Δεν επιλέχθηκαν άρθρα.","No articles selected.");return;}
            using var dialog = new SaveFileDialog { Filter="JSON (*.json)|*.json", FileName="read-later-selection.json", AddExtension=true, DefaultExt="json", OverwritePrompt=true };
            if(dialog.ShowDialog()!=DialogResult.OK)return;
            try {
                host.ReadLater.ExportBackup(dialog.FileName,selected);
                laterStatus.Text=Loc.Pick($"Αποθηκεύτηκαν {selected.Count} άρθρα.",$"Saved {selected.Count} articles.");
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or NotSupportedException) {
                laterStatus.Text=Loc.Pick("Αποτυχία αποθήκευσης αντιγράφου.","Could not save backup.");
            }
        };
        var bookmarks = new FlatButton { Text=Loc.Pick("Εξαγωγή σελιδοδεικτών HTML","Export bookmarks HTML") };
        bookmarks.Click+=(_,_)=>{
            var selected=CheckedLater();
            if(selected.Count==0){laterStatus.Text=Loc.Pick("Επιλέξτε άρθρα για εξαγωγή.","Select articles to export.");return;}
            using var dialog = new SaveFileDialog { Filter="HTML (*.html)|*.html", FileName="opsis-news-bookmarks.html", AddExtension=true, DefaultExt="html", OverwritePrompt=true };
            if(dialog.ShowDialog()!=DialogResult.OK)return;
            try {
                host.ReadLater.ExportBookmarks(dialog.FileName,selected);
                laterStatus.Text=Loc.Pick($"Εξήχθησαν {selected.Count} σελιδοδείκτες.",$"Exported {selected.Count} bookmarks.");
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
                laterStatus.Text=Loc.Pick("Αποτυχία εξαγωγής σελιδοδεικτών.","Bookmark export failed.");
            }
        };
        backupButtons.Controls.Add(exportBackup);backupButtons.Controls.Add(exportSelected);backupButtons.Controls.Add(importBackup);backupButtons.Controls.Add(bookmarks);
        var archiveHeading = new Label
        {
            AutoSize = true, MaximumSize = new Size(740, 0), Margin = new Padding(3, 12, 3, 4),
            Text = Loc.Pick("Αντίγραφα ασφαλείας και σελιδοδείκτες", "Backups and bookmarks")
        };
        backupButtons.AccessibleName = archiveHeading.Text;
        buttons.AccessibleName = actionHeading.Text;
        filters.AccessibleName = Loc.Pick("Φίλτρα άρθρων", "Article filters");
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
            if(MessageBox.Show(Loc.Pick($"Διαγραφή {selected.Count} επιλεγμένων άρθρων;", $"Remove {selected.Count} selected articles?"),
                L("tab.readLater"),MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            if(!host.ReadLater.TryRemove(selected.Select(a=>a.Url)))
                laterStatus.Text=Loc.Pick("Η διαγραφή δεν αποθηκεύτηκε. Η λίστα διατηρήθηκε.","Removal could not be saved. Existing list preserved.");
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
                laterSourceNames=sources;laterSource.Items.Clear();laterSource.Items.Add(Loc.Pick("Όλες οι πηγές","All sources"));
                laterSource.Items.AddRange(sources.Select(s=>(object)(string.IsNullOrEmpty(s)?Loc.Pick("Χωρίς πηγή","No source"):s)).ToArray());
                int match=Array.FindIndex(sources,s=>string.Equals(s,selectedSource,StringComparison.OrdinalIgnoreCase));
                laterSource.SelectedIndex=match+1;
                if(match<0)selectedSource=null;
            } finally {updatingLaterFilters=false;}
        }
        var now=DateTimeOffset.UtcNow;
        DateTimeOffset? since=laterAge?.SelectedIndex switch {1=>now.AddDays(-7),2=>now.AddDays(-30),_=>null};
        var next = ReadLaterStore.Query(items,laterSearch?.Text??"",laterSort?.SelectedIndex??0,selectedSource,since).ToList();
        if (laterShown.SequenceEqual(next) && !string.IsNullOrEmpty(laterStatus.Text)) return;
        var checkedUrls = CheckedLater().Select(a => a.Url).ToHashSet(StringComparer.OrdinalIgnoreCase);
        laterShown = next;
        laterList.ClearRows();
        foreach (var a in laterShown)
            laterList.AddRow($"{a.Source}  —  {a.Title}", checkedUrls.Contains(a.Url));
        laterStatus.Text = host.ReadLater.Items.Count == 0 ? L("msg.readLaterEmpty") :
            Loc.Pick($"{laterShown.Count} από {host.ReadLater.Items.Count} άρθρα — οι ενέργειες αφορούν μόνο τα επιλεγμένα ορατά άρθρα.",
                $"{laterShown.Count} of {host.ReadLater.Items.Count} articles — actions apply only to checked visible articles.");
    }

    /// <summary>Opens a saved article in the browser (http/https only).</summary>
}
