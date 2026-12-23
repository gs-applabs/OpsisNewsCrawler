using System.ComponentModel;
using System.Diagnostics;
using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// N17: a calm reading view of the Crawler: one headline and its feed summary in large type, no panels around it. Arrows (or PageUp/PageDown) move
/// between stories, Enter opens the article, Esc closes. It shows only what the feed delivered; it is not a workspace and does not copy full articles.
/// </summary>
public sealed class FocusReaderForm : Form
{
    private readonly IReadOnlyList<NewsItem> items;
    private int index;
    private readonly Label meta = new() { Dock = DockStyle.Top, Height = 34, AutoEllipsis = true };
    private readonly Label title = new() { Name = "StoryTitle", AutoSize = true, UseMnemonic = false };
    private readonly Label body = new() { Name = "StorySummary", AutoSize = true, UseMnemonic = false };
    private readonly Panel reading = new() { Name = "StoryScroll", Dock = DockStyle.Fill, AutoScroll = true };
    private readonly FlowLayoutPanel textColumn = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
    private readonly Label hint = new() { Dock = DockStyle.Bottom, Height = 30, AutoEllipsis = true };
    private readonly FlatButton previous = new() { Name = "StoryPrevious", Width = 120 };
    private readonly FlatButton next = new() { Name = "StoryNext", Width = 110 };
    private readonly FlatButton open = new() { Name = "StoryOpen", Width = 110 };

    public FocusReaderForm(IReadOnlyList<NewsItem> items, int start = 0)
    {
        this.items = (items ?? throw new ArgumentNullException(nameof(items))).ToArray();
        index = this.items.Count == 0 ? 0 : Math.Clamp(start, 0, this.items.Count - 1);
        Text=Loc.T("intelR5.focus");
        RightToLeft=Loc.IsRtl?RightToLeft.Yes:RightToLeft.No;
        RightToLeftLayout=Loc.IsRtl;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(860, 600);
        MinimumSize = new Size(480, 360);
        KeyPreview = true;
        Padding = new Padding(36, 24, 36, 16);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 11f);
        title.Font = new Font("Segoe UI Semibold", 20f);
        body.Font = new Font("Segoe UI", 14f);
        body.AccessibleRole = AccessibleRole.Text;
        title.AccessibleRole = AccessibleRole.StaticText;
        title.Margin = new Padding(0, 0, 0, 16);
        body.Margin = new Padding(0, 0, 0, 12);
        reading.AccessibleName=Loc.T("intelR5.focus");
        hint.Text = Loc.IsGreek ? "← →: προηγούμενο/επόμενο · ↑ ↓: κύλιση · Enter: άνοιγμα · Esc: κλείσιμο" : "← →: previous/next · ↑ ↓: scroll · Enter: open · Esc: close";
        previous.Text = previous.AccessibleName = Loc.IsGreek ? "Προηγούμενη" : "Previous";
        next.Text = next.AccessibleName = Loc.IsGreek ? "Επόμενη" : "Next";
        open.Text=open.AccessibleName=Loc.T("menu.openArticle");
        previous.Click += (_, _) => MoveStory(-1);
        next.Click += (_, _) => MoveStory(1);
        open.Click += (_, _) => Open();
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(0, 4, 0, 4) };
        actions.Controls.AddRange(new Control[] { previous, next, open });
        textColumn.Controls.Add(title); textColumn.Controls.Add(body); reading.Controls.Add(textColumn);
        Controls.Add(reading); Controls.Add(meta); Controls.Add(actions); Controls.Add(hint);
        reading.ClientSizeChanged += (_, _) => FitText();
        DpiChanged += (_, _) => FitText();
        FitText();
        KeyDown += OnKey;
        Theme.Changed += ApplyLook;
        Disposed += (_, _) => Theme.Changed -= ApplyLook;
        ApplyLook();
        ShowCurrent();
    }

    private void FitText()
    {
        var width = Math.Max(1, reading.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 8);
        var limit = new Size(width, 0);
        if (title.MaximumSize != limit) title.MaximumSize = limit;
        if (body.MaximumSize != limit) body.MaximumSize = limit;
    }

    private void ApplyLook()
    {
        if (IsDisposed) return;
        // High contrast: the system colours, as everywhere else the program follows them.
        var high = SystemInformation.HighContrast;
        BackColor = high ? SystemColors.Window : Theme.Background;
        ForeColor = high ? SystemColors.WindowText : Theme.Text;
        meta.ForeColor = hint.ForeColor = high ? SystemColors.WindowText : Theme.TextMuted;
        reading.BackColor = BackColor;
        title.ForeColor = body.ForeColor = ForeColor;
        foreach (var button in new[] { previous, next, open }) { button.BackColor = BackColor; button.ForeColor = ForeColor; button.Invalidate(); }
    }

    private void ShowCurrent()
    {
        reading.AutoScrollPosition = Point.Empty;
        previous.Enabled = index > 0;
        next.Enabled = index < items.Count - 1;
        open.Enabled = items.Count > 0 && NetGuard.IsPublicHttpUrl(items[index].Url);
        if (items.Count == 0)
        {
            title.Text=Loc.T("widget.empty");
            meta.Text = body.Text = "";
            return;
        }
        var item = items[index];
        meta.Text = HistoryFeedPresentation.IsHistory(item)
            ? $"{index + 1}/{items.Count}  ·  "+HistoryFeedPresentation.DetailLabel(item)
            : $"{index+1}/{items.Count} · {item.Source} · {(item.PublishedAt==DateTimeOffset.MinValue?"—":item.PublishedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm"))}";
        title.Text = item.Title;
        var summary = item.Summary ?? "";
        if (summary.Length > 1500) summary = summary[..1500] + "…";
        body.Text=summary.Length==0?Loc.T("storyR5.noSummary"):summary;
        reading.AutoScrollPosition = Point.Empty;
    }

    private void MoveStory(int delta)
    {
        if (items.Count == 0) return;
        var target = Math.Clamp(index + delta, 0, items.Count - 1);
        if (target == index) return;
        index = target;
        ShowCurrent();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if ((e.KeyCode is Keys.Enter or Keys.Space) && (previous.Focused || next.Focused || open.Focused)) return;
        switch (e.KeyCode)
        {
            case Keys.Escape: Close(); break;
            case Keys.Right: MoveStory(Loc.IsRtl?-1:1);break;
            case Keys.Left: MoveStory(Loc.IsRtl?1:-1);break;
            case Keys.PageDown or Keys.Space:MoveStory(1);break;
            case Keys.PageUp:MoveStory(-1);break;
            case Keys.Up or Keys.Down:
                reading.AutoScrollPosition = new Point(0, Math.Max(0, -reading.AutoScrollPosition.Y + (e.KeyCode == Keys.Down ? 48 : -48)));
                break;
            case Keys.Enter: Open(); break;
            default: return;
        }
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private void Open()
    {
        if (items.Count == 0 || !NetGuard.IsPublicHttpUrl(items[index].Url)) return;
        try { Process.Start(new ProcessStartInfo(items[index].Url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
    }
}
