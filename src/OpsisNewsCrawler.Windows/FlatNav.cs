using System.Drawing.Drawing2D;
using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// The settings navigation: one left rail with group headings (Settings / Sources / Information) and the pages under them,
/// a search box on top and a titled content pane on the right. It replaces the two rows of "pills" the settings window used to have.
/// The rail scrolls when a translation makes it longer than the window.
/// </summary>
internal sealed class FlatNav : Control
{
    // Preserve the familiar rail at normal widths, give the current page
    // more room in a narrow hosted window instead of enlarging the form.
    private int RailWidth => Math.Clamp(Width/4,170,250);
    private const int SearchTop = 12;
    private const int ListTop = 56;
    private const int ItemHeight = 36;
    private const int GroupHeight = 34;
    private const int TitleHeight = 54;
    private static readonly Font GroupFont = new("Segoe UI Semibold", 8.5f);
    private static readonly Font TitleFont = new("Segoe UI Semibold", 13f);

    private sealed record Entry(string Title, Control? Page, int Leaf);

    private readonly List<Entry> entries = new();
    private readonly List<Control> pages = new();
    private readonly TextBox search;
    private readonly List<(Rectangle Rect, int Entry)> hits = new();
    private int selected = -1;     // leaf index of the shown page
    private int hover = -1;        // entry index under the pointer
    private int scrollY;
    private string filter = "";
    private readonly HashSet<int> matchingLeaves = new();

    public event EventHandler? SelectedIndexChanged;

    private Control? badge;
    private Control? footer;
    private bool footerShown;
    private int preferredFooterHeight;
    public void SetFooter(Control value)
    {
        footer = value;
        preferredFooterHeight = value.Height;
        Controls.Add(value);
        LayoutPages();
    }

    public void ShowFooter(bool visible)
    {
        if (footerShown == visible) return;
        footerShown = visible;
        LayoutPages();
    }

    /// <summary>A small control (the animated program icon) shown in the title band of the content pane.</summary>
    public Control? Badge
    {
        get => badge;
        set
        {
            badge = value;
            if (value is not null) { Controls.Add(value); value.BringToFront(); }
            LayoutPages();
        }
    }

    public FlatNav()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = new Font("Segoe UI", 9.5f);
        search = new TextBox
        {
            Size = new Size(RailWidth - 28, 27), BorderStyle = BorderStyle.FixedSingle,
            PlaceholderText = Loc.T("settings.search"), AccessibleName = Loc.T("settings.search"), Font = new Font("Segoe UI", 9f), Tag = "surface"
        };
        search.TextChanged += (_, _) =>
        {
            filter = search.Text.Trim();
            scrollY = 0;
            matchingLeaves.Clear();
            if (filter.Length > 0)
                foreach (var entry in entries.Where(e => e.Page is not null && MatchesText(e))) matchingLeaves.Add(entry.Leaf);
            var firstMatch = entries.FirstOrDefault(e => e.Page is not null && Matches(e));
            if (selected >= 0 && !Matches(entries.First(e => e.Leaf == selected)) && firstMatch is not null) SelectedIndex = firstMatch.Leaf;
            Invalidate();
        };
        Controls.Add(search);
    }

    private bool Rtl => RightToLeft == RightToLeft.Yes;
    private int RailLeft => Rtl ? Math.Max(0, Width - RailWidth) : 0;
    private int ContentLeft => Rtl ? 0 : RailWidth + 1;
    private int ContentWidth => Math.Max(0, Width - RailWidth - 1);

    /// <summary>Number of pages (group headings do not count).</summary>
    public int Count => pages.Count;

    public string SelectedTitle => selected >= 0 ? entries.First(e => e.Leaf == selected).Title : "";

    public int SelectedIndex
    {
        get => selected;
        set
        {
            if (value < 0 || value >= pages.Count || value == selected) return;
            selected = value;
            search.AccessibleDescription = SelectedTitle;
            for (var i = 0; i < pages.Count; i++) pages[i].Visible = i == value;
            LayoutPages();
            RevealSelection();
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void AddGroup(string title) => entries.Add(new Entry(title, null, -1));

    /// <summary>Adds a page under the last group; returns its index.</summary>
    public int AddPage(string title, Control page)
    {
        var leaf = pages.Count;
        page.Dock = DockStyle.None;
        page.Visible = false;
        pages.Add(page);
        entries.Add(new Entry(title, page, leaf));
        Controls.Add(page);
        if (selected < 0) SelectedIndex = 0;
        else LayoutPages();
        Invalidate();
        return leaf;
    }

    private static IEnumerable<string> SearchLabels(Control root)
    {
        foreach (Control child in root.Controls)
        {
            // Search labels and action captions, not input values or live news.
            if (child is Label or FlatButton or FlatCheckBox or FlatCard)
                if (!string.IsNullOrWhiteSpace(child.Text)) yield return child.Text;
            if (!string.IsNullOrWhiteSpace(child.AccessibleName)) yield return child.AccessibleName;
            foreach (var text in SearchLabels(child)) yield return text;
        }
    }

    private static bool ContainsText(string value, string term) =>
        System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(value, term,
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;

    private bool Matches(Entry e) => filter.Length == 0 || matchingLeaves.Contains(e.Leaf);

    internal void SearchFor(string query) => search.Text = query;
    internal bool SearchMatches(int leaf) => leaf >= 0 && leaf < pages.Count && (filter.Length == 0 || matchingLeaves.Contains(leaf));

    private bool MatchesText(Entry e)
    {
        if (e.Page is null) return false;
        var haystack = e.Title + " " + string.Join(" ", SearchLabels(e.Page));
        return filter.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(term => ContainsText(haystack, term));
    }

    private IEnumerable<int> VisibleEntries()
    {
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (e.Page is not null) { if (Matches(e)) yield return i; continue; }
            // a group heading stays only while one of its pages matches
            var any = false;
            for (var j = i + 1; j < entries.Count && entries[j].Page is not null; j++) if (Matches(entries[j])) { any = true; break; }
            if (any) yield return i;
        }
    }

    private int ListHeight => VisibleEntries().Sum(i => entries[i].Page is null ? GroupHeight : ItemHeight);

    private void Measure()
    {
        hits.Clear();
        var view = Math.Max(ItemHeight, Height - ListTop - 10);
        scrollY = Math.Clamp(scrollY, 0, Math.Max(0, ListHeight - view));
        var y = ListTop - scrollY;
        foreach (var i in VisibleEntries())
        {
            var h = entries[i].Page is null ? GroupHeight : ItemHeight;
            hits.Add((new Rectangle(RailLeft + 10, y, RailWidth - 20, h), i));
            y += h;
        }
    }

    private void RevealSelection()
    {
        Measure();
        var hit = hits.FirstOrDefault(h => entries[h.Entry].Leaf == selected && entries[h.Entry].Page is not null);
        if (hit.Rect.IsEmpty) return;
        if (hit.Rect.Top < ListTop) scrollY -= ListTop - hit.Rect.Top;
        else if (hit.Rect.Bottom > Height - 10) scrollY += hit.Rect.Bottom - (Height - 10);
        Measure();
    }

    private void LayoutPages()
    {
        search.SetBounds(RailLeft + 14, SearchTop, Math.Max(1,RailWidth-28), Math.Max(27,search.PreferredHeight));
        var footerHeight = footerShown && footer is not null ? Math.Min(preferredFooterHeight, Math.Max(0, Height - TitleHeight - 100)) : 0;
        foreach (var p in pages) p.SetBounds(ContentLeft, TitleHeight, ContentWidth, Math.Max(0, Height - TitleHeight - footerHeight));
        if (footer is not null)
        {
            footer.Visible = footerHeight > 0;
            if (footerHeight > 0) footer.SetBounds(ContentLeft, Height - footerHeight, ContentWidth, footerHeight);
        }
        if (badge is not null)
            badge.Location = new Point(Rtl ? ContentLeft + 22 : ContentLeft + ContentWidth - badge.Width - 22, Math.Max(2, (TitleHeight - badge.Height) / 2 - 2));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutPages();
        Invalidate();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        LayoutPages();
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e.X < RailLeft || e.X >= RailLeft + RailWidth) return;
        scrollY -= Math.Sign(e.Delta) * ItemHeight * 2;
        Measure();
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var h = -1;
        if (e.Y >= ListTop && e.X >= RailLeft && e.X < RailLeft + RailWidth)
            foreach (var (rect, entry) in hits) if (entries[entry].Page is not null && rect.Contains(e.Location)) h = entry;
        if (h == hover) return;
        hover = h;
        Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = -1;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || e.Y < ListTop) return;
        foreach (var (rect, entry) in hits)
            if (entries[entry].Page is { } && rect.Contains(e.Location)) { SelectedIndex = entries[entry].Leaf; return; }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F)) { search.Focus(); search.SelectAll(); return true; }
        if (keyData == (Keys.Control | Keys.PageDown) || keyData == (Keys.Control | Keys.PageUp))
        {
            var candidates = entries.Where(e=>e.Page is not null&&Matches(e)).Select(e=>e.Leaf).ToArray();
            if(candidates.Length>0)
            {
                int index=Array.IndexOf(candidates,selected);
                SelectedIndex=candidates[Math.Clamp(index<0?0:index+(keyData==(Keys.Control|Keys.PageDown)?1:-1),0,candidates.Length-1)];
            }
            return true;
        }
        if (keyData == Keys.Escape && search.Focused && search.TextLength > 0) { search.Clear(); return true; }
        if (search.Focused && (keyData == Keys.Down || keyData == Keys.Up ||
            keyData == (Keys.Control | Keys.Home) || keyData == (Keys.Control | Keys.End)))
        {
            var candidates = entries.Where(e => e.Page is not null && Matches(e)).Select(e => e.Leaf).ToList();
            if (candidates.Count > 0)
            {
                var index = candidates.IndexOf(selected);
                var next = keyData == (Keys.Control | Keys.Home) ? 0 :
                    keyData == (Keys.Control | Keys.End) ? candidates.Count - 1 :
                    Math.Clamp(index < 0 ? 0 : index + (keyData == Keys.Down ? 1 : -1), 0, candidates.Count - 1);
                SelectedIndex = candidates[next];
            }
            return true;
        }
        if (search.Focused && keyData == Keys.Enter)
        {
            if (selected >= 0 && SearchMatches(selected)) pages[selected].SelectNextControl(null, true, true, true, false);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var hc=SystemInformation.HighContrast;
        var background=hc?SystemColors.Window:Theme.Background;
        var surface=hc?SystemColors.Window:Theme.Surface;
        var ink=hc?SystemColors.WindowText:GalleryColorContrast.Readable(Theme.Text,surface);
        var muted=hc?SystemColors.WindowText:GalleryColorContrast.Readable(Theme.TextMuted,surface);
        var borderColor=hc?SystemColors.WindowText:Theme.Border;
        var accent=hc?SystemColors.Highlight:GalleryColorContrast.Readable(Theme.Accent,surface);
        g.Clear(background);
        Measure();
        search.BackColor = surface;
        search.ForeColor = ink;
        var rtlFlag = Rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left;

        using (var rail = new SolidBrush(surface)) g.FillRectangle(rail, RailLeft, 0, RailWidth, Height);
        using (var line = new Pen(borderColor))
        {
            var x = Rtl ? RailLeft : RailWidth;
            g.DrawLine(line, x, 0, x, Height);
        }

        var clip = g.Save();
        g.SetClip(new Rectangle(RailLeft, ListTop - 4, RailWidth, Math.Max(0, Height - ListTop + 4)));
        foreach (var (rect, i) in hits)
        {
            var entry = entries[i];
            if (rect.Bottom < ListTop - 4 || rect.Top > Height) continue;
            if (entry.Page is null)
            {
                var text = new Rectangle(rect.Left + 8, rect.Top + 8, rect.Width - 12, rect.Height - 8);
                TextRenderer.DrawText(g, Loc.Upper(entry.Title), GroupFont, text, accent,
                    rtlFlag | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                continue;
            }
            var active = entry.Leaf == selected;
            var body = new Rectangle(rect.Left, rect.Top, rect.Width, rect.Height - 2);
            if (active)
            {
                using var path = FlatDraw.Rounded(body, 8);
                using var brush = new SolidBrush(hc?SystemColors.Highlight:FlatDraw.SurfaceHover);
                g.FillPath(brush, path);
                using var pen = new Pen(hc?SystemColors.HighlightText:accent, 3f);
                var bx = Rtl ? body.Right - 2 : body.Left + 2;
                g.DrawLine(pen, bx, body.Top + 8, bx, body.Bottom - 8);
            }
            else if (i == hover)
            {
                using var path = FlatDraw.Rounded(body, 8);
                using var brush = new SolidBrush(hc?SystemColors.Control:FlatDraw.Blend(Theme.Surface, Theme.Text, Theme.IsDark ? .06 : .04));
                g.FillPath(brush, path);
            }
            var textRect = new Rectangle(body.Left + 16, body.Top, body.Width - 28, body.Height);
            var rowInk=active?(hc?SystemColors.HighlightText:GalleryColorContrast.Readable(Theme.Text,FlatDraw.SurfaceHover)):muted;
            TextRenderer.DrawText(g, entry.Title, Font, textRect, rowInk,
                rtlFlag | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
        if (hits.Count == 0)
            TextRenderer.DrawText(g, Loc.T("settings.noResults"), Font, new Rectangle(RailLeft + 14, ListTop + 4, RailWidth - 28, 44), muted,
                TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        g.Restore(clip);

        // the title of the page that is shown
        if (selected >= 0)
        {
            var reserve = badge is null ? 0 : badge.Width + 12;
            var title = new Rectangle(ContentLeft + 22 + (Rtl ? reserve : 0), 10, Math.Max(0, ContentWidth - 44 - reserve), 34);
            TextRenderer.DrawText(g, SelectedTitle, TitleFont, title, hc?SystemColors.WindowText:GalleryColorContrast.Readable(Theme.Text,background),
                rtlFlag | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            using var line = new Pen(borderColor);
            g.DrawLine(line, ContentLeft + 18, TitleHeight - 2, ContentLeft + ContentWidth - 18, TitleHeight - 2);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) foreach (var p in pages) p.Dispose();
        base.Dispose(disposing);
    }
}
