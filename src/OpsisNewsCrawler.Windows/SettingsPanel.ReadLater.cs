using OpsisNewsCrawler.Core;
using System.ComponentModel;

namespace OpsisNewsCrawler.Windows;

/// <summary>P0 extracted ReadLater settings pages. Shares the existing instance fields and theme infrastructure.</summary>
public sealed partial class SettingsPanel
{
    private TextBox? laterSearch;
    private ComboBox? laterSort;
    private Control BuildReadLater()
    {
        var page = NewPage(out var flow);
        flow.Controls.Add(Note(L("note.readLater"), 700));
        var card = new FlatCard(L("tab.readLater"));
        var inner = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var filters = new FlowLayoutPanel { AutoSize=true, WrapContents=true };
        laterSearch = new TextBox { Width=285, MaxLength=200, PlaceholderText=Loc.Pick("Αναζήτηση τίτλου, πηγής ή URL","Search title, source or URL"),
            AccessibleName=Loc.Pick("Αναζήτηση αποθηκευμένων ειδήσεων","Search saved articles") };
        laterSort = new ComboBox { Width=185, DropDownStyle=ComboBoxStyle.DropDownList,
            AccessibleName=Loc.Pick("Ταξινόμηση","Sort order") };
        laterSort.Items.AddRange(new object[]{Loc.Pick("Νεότερα πρώτα","Newest first"),Loc.Pick("Παλαιότερα πρώτα","Oldest first"),Loc.Pick("Κατά πηγή","By source")});
        laterSort.SelectedIndex=0;
        filters.Controls.Add(laterSearch);filters.Controls.Add(laterSort);
        var clear = new FlatButton { Text=Loc.Pick("Καθαρισμός","Clear") };
        clear.Click+=(_,_)=>laterSearch.Clear();filters.Controls.Add(clear);
        inner.Controls.Add(filters);
        laterList = new FlatList { Width = 740, Height = 320 };
        laterList.SetShowChecks(true);
        inner.Controls.Add(laterList);
        var open = new FlatButton { Text = L("btn.open") };
        var remove = new FlatButton { Text = L("btn.removeFeed") };
        var all = new FlatButton { Text = L("btn.selectAll") };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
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
        buttons.Controls.Add(none);buttons.Controls.Add(copy);
        inner.Controls.Add(buttons);
        laterStatus = new Label { AutoSize = true, Tag = "muted", MaximumSize = new Size(780, 0), Margin = new Padding(0, 6, 0, 0) };
        inner.Controls.Add(laterStatus);
        card.Controls.Add(inner);
        flow.Controls.Add(card);

        open.Click += (_, _) =>
        {
            foreach (var a in CheckedLater().Take(20)) OpenInBrowser(a.Url);
        };
        remove.Click += (_, _) => host.ReadLater.Remove(CheckedLater().Select(a => a.Url));
        all.Click += (_, _) =>
        {
            for (var i = 0; i < laterShown.Count; i++) laterList.SetChecked(i, true);
        };
        // Populate only on demand; saved articles remain available in the existing store.
        laterShown = new();
        laterSearch.TextChanged+=(_,_)=>RefreshReadLater();
        laterSort.SelectedIndexChanged+=(_,_)=>RefreshReadLater();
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
        if (IsDisposed || Disposing || !PageVisible("readLater") || laterList is null || laterList.IsDisposed) return;
        var next = ReadLaterStore.Query(host.ReadLater.Items,laterSearch?.Text??"",laterSort?.SelectedIndex??0).ToList();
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
