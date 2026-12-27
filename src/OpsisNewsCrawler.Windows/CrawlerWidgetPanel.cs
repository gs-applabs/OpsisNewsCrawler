using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Plugin.Abstractions;
using System.Diagnostics;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// Opt-in desktop widget with the existing Opsis theme tokens. Data is drawn from the
/// Crawler's in-memory state; it has no hidden network polling, and a hidden widget stops its timer.
/// </summary>
public sealed class CrawlerWidgetPanel : UserControl
{
    private readonly TickerHost host;
    private readonly string kind;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 30_000 };
    private readonly Label heading = new() { Dock = DockStyle.Top, Height = 36, AutoEllipsis = true };
    private readonly ListBox items = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, IntegralHeight = false };
    private readonly Label emptyState = new()
    {
        Name = "widget-empty-state", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
        Padding = new Padding(12), Visible = false, AccessibleRole = AccessibleRole.StaticText
    };
    private readonly FlowLayoutPanel gallery = new()
    {
        Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown,
        WrapContents = false, Padding = new Padding(6), Visible = false,
        AccessibleName = "Opsis Newsroom Gallery"
    };
    private readonly Label breakingBanner = new()
    {
        Dock = DockStyle.Top, Height = 30, Visible = false,
        TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 4, 0),
        AccessibleRole = AccessibleRole.StaticText
    };
    internal sealed record GalleryCardIdentity(string Text, string? Url, string Name, string Description);
    private GalleryCardIdentity[] gallerySignature = [];
    private bool resizingGallery;
    private bool highContrast;
    private bool newsVisibilityRegistered;
    private readonly Font baseWidgetFont;
    private bool widgetDisposed;
    private Font? scaledFont, scaledHeadingFont;
    private int appliedFontScale = -1;
    private readonly List<NewsItem> visible = new();
    private int refreshQueued;
    private readonly IDisposable eventSubscription;

    public CrawlerWidgetPanel(TickerHost host, string kind)
    {
        this.host = host ?? throw new ArgumentNullException(nameof(host));
        this.kind = kind;
        Dock = DockStyle.Fill;
        MinimumSize = new Size(210, 110);
        baseWidgetFont = new Font("Segoe UI", 9.5f);
        Font = baseWidgetFont;
        heading.Text = kind.ToUpperInvariant();
        heading.Padding = new Padding(12, 6, 0, 0);
        heading.AccessibleRole = AccessibleRole.StaticText;
        items.AccessibleRole = AccessibleRole.List;
        items.AccessibleName = "Opsis " + kind + " feed";
        items.SelectedIndexChanged += (_, _) =>
        {
            var selected = items.SelectedIndex;
            items.AccessibleDescription = selected >= 0 && selected < visible.Count
                ? SafeAccessibilityText($"{visible[selected].Title}. {visible[selected].Summary}") : heading.Text;
        };
        items.MouseDoubleClick += (_, e) =>
        {
            var hit = items.IndexFromPoint(e.Location);
            if (hit != ListBox.NoMatches && hit == items.SelectedIndex) OpenSelected();
        };
        items.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { OpenSelected(); e.Handled = true; } };
        Controls.Add(items);
        Controls.Add(gallery);
        Controls.Add(emptyState);
        Controls.Add(breakingBanner);
        Controls.Add(heading);
        gallery.Resize += (_, _) => ResizeGalleryCards();
        gallery.DpiChangedAfterParent += (_, _) => ResizeGalleryCards();
        Theme.Changed += ApplyTheme;
        Theme.HostAccentChanged += ApplyTheme;
        if (kind is "news" or "breaking") host.NewsWidgetUpdated += RequestRefresh;
        if(kind=="markets")host.QuotesUpdated+=RequestRefresh;
        if(kind=="weather")host.WeatherUpdated+=RequestRefresh;
        Loc.Changed += RefreshSafe;
        if (kind == "history") PluginFeeds.Changed += RequestRefresh;
        timer.Tick += (_, _) =>
        {
            if (kind == "news") host.NewsWidgetCategoryChanged();
            RefreshSafe();
        };
        eventSubscription = SuiteEventHub.Subscribe(e =>
        {
            if (e.Kind.ToString().Equals(kind switch { "markets" => "Market", "history" => "Calendar", _ => kind }, StringComparison.OrdinalIgnoreCase))
                RequestRefresh();
        }, replay: false);
        ApplyTheme();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RefreshSafe();
        if (Visible)
        {
            timer.Start();
            UpdateNewsWidgetVisibility();
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (newsVisibilityRegistered)
        {
            newsVisibilityRegistered = false;
            host.SetWidgetVisible(kind, false);
        }
        if (!widgetDisposed) timer.Stop();
        Interlocked.Exchange(ref refreshQueued, 0);
        base.OnHandleDestroyed(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (IsDisposed || widgetDisposed) return;
        if (Visible && IsHandleCreated) { timer.Start(); RefreshSafe(); }
        else timer.Stop();
        UpdateNewsWidgetVisibility();
    }

    private void UpdateNewsWidgetVisibility()
    {
        if (kind is not ("news" or "markets" or "weather" or "breaking")) return;
        var shouldRegister = !IsDisposed && Visible && IsHandleCreated;
        if (newsVisibilityRegistered == shouldRegister) return;
        newsVisibilityRegistered = shouldRegister;
        host.SetWidgetVisible(kind, shouldRegister);
    }

    private void ApplyTheme()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            if (IsHandleCreated)
                try { BeginInvoke(new Action(ApplyTheme)); }
                catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }
            return;
        }
        highContrast = SystemInformation.HighContrast;
        var surface = highContrast ? SystemColors.Window : Theme.Surface;
        var foreground = highContrast ? SystemColors.WindowText : GalleryColorContrast.Readable(Theme.Text, surface);
        BackColor = surface;
        ForeColor = foreground;
        var accent = highContrast ? SystemColors.Highlight : WidgetAccent();
        heading.ForeColor = GalleryColorContrast.ContrastRatio(accent, surface) >= 4.5 && !highContrast
            ? accent : foreground;
        heading.BackColor = surface;
        items.BackColor = surface;
        items.ForeColor = foreground;
        emptyState.BackColor = surface;
        emptyState.ForeColor = foreground;
        gallery.BackColor = highContrast ? SystemColors.Window : Theme.Background;
        breakingBanner.BackColor = accent;
        breakingBanner.ForeColor = highContrast ? SystemColors.HighlightText : GalleryColorContrast.Foreground(accent);
        // Theme changes do not rebuild the data or create redundant network traffic.
        foreach (Control card in gallery.Controls)
            StyleGalleryCard(card);
        Invalidate();
    }

    // SuiteEventHub observers run off the UI thread. One pending BeginInvoke at
    // most: a breaking-news burst must not enqueue thousands of UI messages.
    private void RequestRefresh()
    {
        if (IsDisposed || !IsHandleCreated || !Visible || Interlocked.Exchange(ref refreshQueued, 1) != 0)
            return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                Interlocked.Exchange(ref refreshQueued, 0);
                if (!IsDisposed) RefreshSafe();
            }));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            Interlocked.Exchange(ref refreshQueued, 0);
        }
    }

    private void RefreshSafe()
    {
        if (IsDisposed || !Visible || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(RefreshSafe)); }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }
            return;
        }
        if (highContrast != SystemInformation.HighContrast) ApplyTheme();
        var profile = WidgetStudio.Resolve(host.Config.WidgetProfiles, kind);
        ApplyFontScale(profile.FontScalePercent);
        var galleryMode = (profile.Layout == "gallery" && WidgetStudio.CanUseGallery(kind))
            || (profile.Layout == "market-cards" && WidgetStudio.CanUseMarketCards(kind))
            || (profile.Layout == "weather-cards" && WidgetStudio.CanUseWeatherCards(kind));
        var selectedIndex = items.SelectedIndex;
        var selected = selectedIndex >= 0 && selectedIndex < visible.Count ? visible[selectedIndex] : null;
        var topIndex = items.Items.Count > 0 ? items.TopIndex : -1;
        var top = topIndex >= 0 && topIndex < visible.Count ? visible[topIndex] : null;
        var next = host.WidgetSnapshot(kind).Take(profile.MaxItems).ToArray();
        emptyState.Text = Loc.T(kind == "breaking" && !host.Config.BreakingEnabled
            ? "widget.breakingDisabled" : "widget.empty");
        gallery.AccessibleName = Loc.T("widget.galleryName");
        items.AccessibleName = Loc.T("widget.feed", WidgetStudio.Title(kind));
        emptyState.Visible = next.Length == 0;
        items.Visible = next.Length > 0 && !galleryMode;
        gallery.Visible = next.Length > 0 && galleryMode;
        var lines = next.Select(line => kind == "markets"
            ? WidgetStudio.FormatMarketLine(line, profile)
            : WidgetStudio.FormatLine(line.Title, HistoryFeedPresentation.IsHistory(line)?"":line.Source, line.PublishedAt,
                profile, allowTime: kind != "history")).ToArray();
        static bool SameStory(NewsItem a, NewsItem b) => a.Title == b.Title && a.Url == b.Url && a.Source == b.Source;
        var unchanged = visible.Count == next.Length && items.Items.Count == lines.Length &&
            next.Select((story, i) => SameStory(story, visible[i]) && Equals(items.Items[i], lines[i])).All(x => x);
        visible.Clear();
        visible.AddRange(next);
        items.BeginUpdate();
        try
        {
            if (!unchanged)
            {
                items.Items.Clear();
                items.Items.AddRange(lines);
                if (selected is not null)
                {
                    var index = visible.FindIndex(x => SameStory(x, selected));
                    if (index >= 0) items.SelectedIndex = index;
                }
                if (top is not null && visible.Count > 0)
                {
                    var index = visible.FindIndex(x => SameStory(x, top));
                    items.TopIndex = index >= 0 ? index : Math.Clamp(topIndex, 0, visible.Count - 1);
                }
            }
            items.ItemHeight = Math.Max(profile.Layout == "context" ? 26 : 23,
                items.Font.Height + 6);
            heading.Text = kind=="history" && visible.FirstOrDefault(HistoryFeedPresentation.IsHistory) is { } history
                ? WidgetStudio.Title(kind)+" · "+HistoryFeedPresentation.DayLabel(history.PublishedAt)+
                    (profile.ShowSource?(Loc.IsGreek?" · Χρονικολόγιο":" · Chronikologio"):"")
                : WidgetStudio.Title(kind);
            breakingBanner.Visible = galleryMode && kind == "breaking" && visible.Count > 0;
            if (breakingBanner.Visible)
                breakingBanner.Text = $"  {Loc.T("widget.banner")}  ·  {visible.Count}";
            if (galleryMode) RefreshGallery(profile);
            else if (gallery.Controls.Count != 0)
            {
                ClearGallery();
                gallerySignature = [];
            }
            var currentSelection = items.SelectedIndex;
            items.AccessibleDescription = currentSelection >= 0 && currentSelection < visible.Count
                ? SafeAccessibilityText($"{visible[currentSelection].Title}. {visible[currentSelection].Summary}")
                : visible.Count == 0
                ? Loc.T("widget.empty")
                : SafeAccessibilityText(string.Join(". ", visible.Take(3).Select(x => x.Title)));
        }
        finally { items.EndUpdate(); }
    }

    private void ApplyFontScale(int percent)
    {
        var safePercent = Math.Clamp(percent, 80, 160);
        if (appliedFontScale == safePercent) return;
        var size = Math.Clamp(9.5f * safePercent / 100f, 8f, 16f);
        var next = new Font("Segoe UI", size, FontStyle.Regular, GraphicsUnit.Point);
        var prior = scaledFont;
        var priorHeading = scaledHeadingFont;
        scaledFont = next;
        scaledHeadingFont = new Font(next, FontStyle.Bold);
        appliedFontScale = safePercent;
        // One font object owned by this panel; existing cards inherit
        // gallery.Font, avoiding a new GDI font per item or timer tick.
        gallery.Font = next;
        items.Font = next;
        heading.Font = scaledHeadingFont;
        heading.Height = Math.Max(36, heading.Font.Height + 15);
        breakingBanner.Font = scaledHeadingFont;
        breakingBanner.Height = Math.Max(30, breakingBanner.Font.Height + 10);
        emptyState.Font = next;
        prior?.Dispose();
        priorHeading?.Dispose();
        ResizeGalleryCards();
    }

    // Do not match by display text or row index: the feed can reorder while
    // an article is being read, and different stories may share a headline.
    internal static int FindRetainedGalleryItem(IReadOnlyList<NewsItem> current, NewsItem? previous)
    {
        if (previous is null) return -1;
        int found = -1;
        for (int i = 0; i < current.Count; i++)
        {
            var item = current[i];
            if (item.Url != previous.Url || item.Title != previous.Title || item.Source != previous.Source) continue;
            if (found >= 0) return -1; // ambiguous: never focus the wrong article
            found = i;
        }
        return found;
    }

    private void RefreshGallery(WidgetStudioProfile profile)
    {
        // Fixed-size, in-memory signatures avoid rebuilding 30 WinForms controls
        // on each timer tick and reduce GDI pressure in an always-running host.
        var cards = visible.Select(x => kind == "markets"
            ? WidgetStudio.MarketCardText(x.Source, x.Title,
                x.PublishedAt, x.Trend, profile, Loc.IsGreek, localized: true)
            : kind == "weather" ? WidgetStudio.WeatherCardText(x.Title, x.Summary, x.Source,
                x.PublishedAt, profile, Loc.IsGreek, localized: true)
            : WidgetStudio.GalleryCardText(
                x.Title, x.Summary, HistoryFeedPresentation.IsHistory(x)?"":x.Source, x.PublishedAt, profile,
                Loc.IsGreek, x.Breaking || kind == "breaking", kind == "history",
                relatedReports: x.StoryReports?.Count ?? 0, localized: true)).ToArray();
        var signature = cards.Select((text, i) => new GalleryCardIdentity(text, visible[i].Url,
            SafeAccessibilityText(visible[i].Title), SafeAccessibilityText(visible[i].Summary ?? ""))).ToArray();
        if (gallerySignature.SequenceEqual(signature) && gallery.Controls.Count == cards.Length) return;
        // Capture the top visible card and focused article before disposing old controls.
        // Control.Top is relative to the scrolled viewport, not the document.
        var oldCards = gallery.Controls.Cast<Control>().ToArray();
        var anchor = oldCards.FirstOrDefault(c => c.Bottom > gallery.Padding.Top && c.Top < gallery.ClientSize.Height);
        var anchorIndex = FindRetainedGalleryItem(visible, anchor?.Tag as NewsItem);
        int anchorTop = anchor?.Top ?? 0;
        var oldScroll = new Point(-gallery.AutoScrollPosition.X, -gallery.AutoScrollPosition.Y);
        var focusedIndex = FindRetainedGalleryItem(visible,
            oldCards.FirstOrDefault(c => c.ContainsFocus)?.Tag as NewsItem);
        gallerySignature = signature;
        gallery.SuspendLayout();
        try
        {
            ClearGallery();
            for (var i = 0; i < cards.Length; i++)
            {
                var snapshot = visible[i];
                var size = GalleryColorContrast.CardHeightForDpi(gallery.DeviceDpi, appliedFontScale);
                // Quotes and other items without a permitted destination are
                // text cards, not disabled or deceptive clickable buttons.
                var url = snapshot.Url;
                var navigable = NetGuard.IsPublicHttpUrl(url);
                Control card;
                if (navigable)
                {
                    var button = new Button
                    {
                        AutoSize = false, Height = size, Width = GalleryCardWidth(),
                        Margin = new Padding(2, 2, 2, 7), Padding = new Padding(12, 8, 10, 8),
                        FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft,
                        UseVisualStyleBackColor = false, UseMnemonic = false, AutoEllipsis = true,
                        Text = cards[i], TabStop = true,
                        AccessibleRole = AccessibleRole.PushButton,
                        AccessibleName = signature[i].Name,
                        AccessibleDescription = signature[i].Description
                    };
                    button.Click += async (_, _) => await OpenItemAsync(snapshot);
                    card = button;
                }
                else
                {
                    card = new Label
                    {
                        AutoSize = false, Height = size, Width = GalleryCardWidth(),
                        Margin = new Padding(2, 2, 2, 7), Padding = new Padding(12, 8, 10, 8),
                        TextAlign = ContentAlignment.MiddleLeft,
                        Text = cards[i], TabStop = false, AutoEllipsis = true, UseMnemonic = false,
                        AccessibleRole = AccessibleRole.StaticText,
                        AccessibleName = signature[i].Name,
                        AccessibleDescription = signature[i].Description
                    };
                }
                // Retain native Button/Label input and accessibility. Paint
                // the text hierarchy using the existing panel-owned fonts.
                card.Tag = snapshot;
                card.Paint += (_, e) => PaintGalleryCard(card, e.Graphics);
                card.MouseEnter += (_, _) => card.Invalidate();
                card.MouseLeave += (_, _) => card.Invalidate();
                card.GotFocus += (_, _) => card.Invalidate();
                card.LostFocus += (_, _) => card.Invalidate();
                StyleGalleryCard(card);
                gallery.Controls.Add(card);
                // The card inherits the gallery's scaled font only after parenting.
                SizeGalleryCard(card);
            }
        }
        finally { gallery.ResumeLayout(true); }
        // Restore only focus that belonged to a surviving actionable card.
        // A refresh must never activate the widget from another window.
        if (focusedIndex >= 0 && focusedIndex < gallery.Controls.Count &&
            gallery.Controls[focusedIndex] is Button target && target.CanFocus)
            target.Focus();
        if (anchorIndex >= 0 && anchorIndex < gallery.Controls.Count)
        {
            int documentTop = gallery.Controls[anchorIndex].Top - gallery.AutoScrollPosition.Y;
            gallery.AutoScrollPosition = new Point(oldScroll.X, Math.Max(0, documentTop - anchorTop));
        }
        else
            gallery.AutoScrollPosition = oldScroll;
    }

    private int GalleryCardWidth() => GalleryColorContrast.CardWidth(
        gallery.ClientSize.Width, gallery.Padding.Horizontal,
        SystemInformation.VerticalScrollBarWidth, 4);

    private void SizeGalleryCard(Control card)
    {
        var width = GalleryCardWidth();
        // Keep the normal card height as a minimum, but allow wrapped content
        // to grow on narrow monitors and at the user's largest font setting.
        var textWidth = Math.Max(24, width - card.Padding.Horizontal - 8);
        var parts = card.Text.Replace("\r","").Split('\n',2);
        var flags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl;
        var headHeight=TextRenderer.MeasureText(parts[0],scaledHeadingFont??card.Font,new Size(textWidth,int.MaxValue),flags).Height;
        var bodyHeight=parts.Length>1?TextRenderer.MeasureText(parts[1],card.Font,new Size(textWidth,int.MaxValue),flags).Height:0;
        var height = GalleryColorContrast.CardHeightForContent(gallery.DeviceDpi,
            appliedFontScale, headHeight+bodyHeight+(bodyHeight>0?6:0), card.Padding.Vertical + 12);
        if (card.Width != width) card.Width = width;
        if (card.Height != height) card.Height = height;
    }

    private void ResizeGalleryCards()
    {
        if (IsDisposed || resizingGallery) return;
        resizingGallery = true;
        gallery.SuspendLayout();
        try
        {
            foreach (Control card in gallery.Controls)
                SizeGalleryCard(card);
        }
        finally
        {
            try { gallery.ResumeLayout(true); }
            finally { resizingGallery = false; }
        }
    }

    private Color WidgetAccent()
    {
        var profile = WidgetStudio.Resolve(host.Config.WidgetProfiles, kind);
        return host.HostedByOpsis && profile.AccentMode == "host"
            ? Theme.HostAccent : Theme.Accent;
    }

    private void StyleGalleryCard(Control card)
    {
        card.BackColor = highContrast ? SystemColors.Window : Theme.Surface;
        card.ForeColor = highContrast ? SystemColors.WindowText : GalleryColorContrast.Readable(Theme.Text, card.BackColor);
        if (card is Button button)
        {
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = highContrast ? SystemColors.WindowText : kind == "breaking" ? WidgetAccent() : Theme.Border;
            var hover = highContrast ? SystemColors.Window : Theme.Background;
            if (GalleryColorContrast.ContrastRatio(card.ForeColor, hover) < 4.5) hover = card.BackColor;
            button.FlatAppearance.MouseOverBackColor = hover;
            button.FlatAppearance.MouseDownBackColor = hover;
        }
        else if (card is Label label)
        {
            label.BorderStyle = BorderStyle.FixedSingle;
        }
    }

    private void PaintGalleryCard(Control card, Graphics g)
    {
        // Leave native high-contrast rendering intact. No image download,
        // new widget class, animation clock or change to clickable destinations.
        if(highContrast||card.Width<28||card.Height<28)return;
        var bounds=card.ClientRectangle;
        bool active=card is Button && card.ClientRectangle.Contains(card.PointToClient(Cursor.Position));
        var surface=active?Theme.Background:Theme.Surface;
        var text=GalleryColorContrast.Readable(Theme.Text,surface);
        var muted=GalleryColorContrast.Readable(Theme.TextMuted,surface);
        var snapshot=card.Tag as NewsItem;
        var accent=kind=="markets"&&snapshot?.Trend>0?Color.SeaGreen:
            kind=="markets"&&snapshot?.Trend<0?Color.Firebrick:
            kind=="breaking"?WidgetAccent():Theme.Border;
        using var bg=new SolidBrush(surface);
        using var stripe=new SolidBrush(accent);
        using var border=new Pen(card.Focused?WidgetAccent():Theme.Border,card.Focused?2:1);
        g.FillRectangle(bg,bounds);
        g.DrawRectangle(border,1,1,bounds.Width-3,bounds.Height-3);
        g.FillRectangle(stripe,Loc.IsRtl?bounds.Right-6:bounds.Left+2,3,4,bounds.Height-6);
        var inner=Rectangle.Inflate(bounds,-12,-9);
        if(inner.Width<12||inner.Height<12)return;
        var parts=card.Text.Replace("\r","").Split('\n',2);
        var direction=Loc.IsRtl?TextFormatFlags.RightToLeft|TextFormatFlags.Right:TextFormatFlags.Left;
        var flags=direction|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
        var headFont=scaledHeadingFont??card.Font;
        int measured=TextRenderer.MeasureText(parts[0],headFont,new Size(inner.Width,int.MaxValue),flags).Height;
        int headerHeight=Math.Clamp(measured,1,inner.Height);
        TextRenderer.DrawText(g,parts[0],headFont,new Rectangle(inner.X,inner.Y,inner.Width,headerHeight),text,flags);
        if(parts.Length>1&&inner.Height>headerHeight+5)
            TextRenderer.DrawText(g,parts[1],card.Font,new Rectangle(inner.X,inner.Y+headerHeight+5,
                inner.Width,inner.Height-headerHeight-5),muted,flags);
        if(card.Focused)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(bounds,-4,-4),text,surface);
    }

    private void ClearGallery()
    {
        foreach (Control child in gallery.Controls.Cast<Control>().ToArray())
        {
            gallery.Controls.Remove(child);
            child.Dispose();
        }
    }

    private static string SafeAccessibilityText(string input)
    {
        var normalized = input.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return normalized.Length > 512 ? normalized[..511] + "…" : normalized;
    }

    private async void OpenSelected()
    {
        var index = items.SelectedIndex;
        if (index < 0 || index >= visible.Count) return;
        await OpenItemAsync(visible[index]);
    }

    private Task OpenItemAsync(NewsItem item)
    {
        if (TickerHost.IsWeatherNotice(item)) return WeatherWarningNavigation.OpenAsync(this, item);
        OpenUrl(item.Url);
        return Task.CompletedTask;
    }

    private static void OpenUrl(string? url)
    {
        if (!NetGuard.IsPublicHttpUrl(url)) return;
        try { Process.Start(new ProcessStartInfo(url!) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    protected override void Dispose(bool disposing)
    {
        // Dispose the owned font only after WinForms has disposed child controls
        // which may still reference the same Font object.
        var releaseBaseFont = disposing && !widgetDisposed;
        var releaseFont = releaseBaseFont ? scaledFont : null;
        var releaseHeading = releaseBaseFont ? scaledHeadingFont : null;
        if (disposing && !widgetDisposed)
        {
            widgetDisposed = true;
            timer.Stop(); timer.Dispose();
            if (newsVisibilityRegistered)
            {
                newsVisibilityRegistered = false;
                host.SetWidgetVisible(kind, false);
            }
            eventSubscription.Dispose();
            Theme.Changed -= ApplyTheme;
            Theme.HostAccentChanged -= ApplyTheme;
            if (kind is "news" or "breaking") host.NewsWidgetUpdated -= RequestRefresh;
            if(kind=="markets")host.QuotesUpdated-=RequestRefresh;
            if(kind=="weather")host.WeatherUpdated-=RequestRefresh;
            Loc.Changed -= RefreshSafe;
            if (kind == "history") PluginFeeds.Changed -= RequestRefresh;
            ClearGallery();
            scaledFont = scaledHeadingFont = null;
        }
        base.Dispose(disposing);
        releaseFont?.Dispose();
        releaseHeading?.Dispose();
        if (disposing && releaseBaseFont) baseWidgetFont.Dispose();
    }
}
