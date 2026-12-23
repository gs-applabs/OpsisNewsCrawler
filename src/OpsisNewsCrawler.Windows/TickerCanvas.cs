using OpsisNewsCrawler.Core;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// Draws the news strip itself (no child controls): icon + source + title for every item,
/// repeated twice so the loop is seamless. Also does hit-testing for hover and clicks.
/// Everything is drawn into an off-screen 32-bit bitmap WITH ALPHA and copied to the window as is, so the window's
/// backdrop (glass / clear taskbar) shows through wherever nothing is drawn, dark and light text are both opaque,
/// and the optional edge fade is a real fade to transparent.
/// Control subclasses expose methods instead of properties so the WinForms designer analyzers stay quiet.
/// </summary>
internal sealed class TickerCanvas : Control
{
    private const int LeftPad = 16;
    private const int IconGap = 7;
    private const int SourceTitleGap = 5;
    private const int ItemGap = 44;
    private const int HoverPad = 7;
    private const int FadeWidth = 56;

    private Color sourceColor = Color.FromArgb(125, 190, 255);
    private Color titleColor = Color.FromArgb(235, 235, 240);
    private Color hoverTitleColor = Color.White;
    private Color hoverOverlay = Color.FromArgb(48, 255, 255, 255);
    private Color? solidFill;
    private bool passThrough;
    private bool editHint;
    private bool edgeFade;

    /// <summary>When above 0 a thin outline follows the rounded shape of the window (so a transparent bar still shows its shape).</summary>
    public int OutlineRadius { get; set; }
    private bool uppercase;
    private bool darkSurface = true;
    private bool divider;

    // breaking news intro (seconds since it started; < 0 = not running) and the live button
    private double alertT = -1;
    private bool liveVisible;
    private long lastPulseInvalidate;
    private Bitmap? alertIcon;
    private const double AlertContentAt = 3.4;
    private const double AlertEnd = 3.9;

    private static readonly Color[] BadgeColors =
    {
        Color.FromArgb(52, 120, 246), Color.FromArgb(232, 93, 117), Color.FromArgb(46, 160, 120),
        Color.FromArgb(214, 140, 40), Color.FromArgb(140, 90, 220), Color.FromArgb(40, 150, 190)
    };

    private static readonly Bitmap MeasureBitmap = new(1, 1);
    private static readonly Graphics MeasureGraphics = CreateMeasureGraphics();
    private static readonly StringFormat TextFormat = CreateFormat();
    private static readonly StringFormat TextFormatRtl = CreateRtlFormat();

    private static StringFormat CreateRtlFormat()
    {
        var f = CreateFormat();
        f.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        return f;
    }

    private static Graphics CreateMeasureGraphics()
    {
        var g = Graphics.FromImage(MeasureBitmap);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        return g;
    }

    private static StringFormat CreateFormat() => new(StringFormat.GenericTypographic)
    {
        FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip,
        Trimming = StringTrimming.None
    };

    private sealed class Entry
    {
        public Entry(NewsItem item, string host, string source, string title, int x, int sourceWidth, int width)
        {
            Item = item;
            Host = host;
            Source = source;
            Title = title;
            X = x;
            SourceWidth = sourceWidth;
            Width = width;
        }

        public NewsItem Item { get; }
        public string Host { get; }
        public string Source { get; }   // as drawn (maybe upper-cased)
        public string Title { get; }
        public int X { get; }
        public int SourceWidth { get; }
        public int Width { get; }   // includes the gap that separates it from the next item
    }

    private readonly List<Entry> entries = new();
    private IReadOnlyList<NewsItem> items = Array.Empty<NewsItem>();
    private Font titleFont = new("Segoe UI", 10f, FontStyle.Regular);
    private Font sourceFont = new("Segoe UI", 10f, FontStyle.Bold);
    private Font badgeFont = new("Segoe UI", 7.5f, FontStyle.Bold);
    private Font? toastFont, alertTextFont, liveButtonFont;
    private float fontScale = 1f;

    private string fontFamilyName = "Segoe UI";
    private float textPercent = 1f;

    /// <summary>Text, icons and gaps follow the height of the bar: 1 = the normal 42 px strip.</summary>
    public void SetFontScale(float scale)
    {
        scale = Math.Clamp(scale, 0.7f, 3f);
        if (Math.Abs(scale - fontScale) < 0.01f) return;
        fontScale = scale;
        RebuildFonts();
    }

    /// <summary>The font of the text (empty or not installed = Segoe UI) and its size in percent of the normal size for this bar height.</summary>
    public void SetTextStyle(string? family, int percent)
    {
        var name = string.IsNullOrWhiteSpace(family) || !FontInstalled(family) ? "Segoe UI" : family.Trim();
        var factor = Math.Clamp(percent, AppConfig.MinFontPercent, AppConfig.MaxFontPercent) / 100f;
        if (name == fontFamilyName && Math.Abs(factor - textPercent) < 0.001f) return;
        fontFamilyName = name;
        textPercent = factor;
        RebuildFonts();
    }

    private static readonly Lazy<HashSet<string>> InstalledFonts = new(() =>
    {
        using var all = new System.Drawing.Text.InstalledFontCollection();
        return new HashSet<string>(all.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
    });

    public static bool FontInstalled(string family) => InstalledFonts.Value.Contains(family.Trim());

    private void RebuildFonts()
    {
        titleFont.Dispose();
        sourceFont.Dispose();
        badgeFont.Dispose();
        var size = fontScale * textPercent;
        titleFont = new Font(fontFamilyName, 10f * size, FontStyle.Regular);
        sourceFont = new Font(fontFamilyName, 10f * size, FontStyle.Bold);
        badgeFont = new Font(fontFamilyName, 7.5f * size, FontStyle.Bold);
        BuildLayout();
        Invalidate();
    }

    private bool centerWhenStatic;

    /// <summary>A bar whose content fits stands still in the middle instead of at the left edge (the small weather bar).</summary>
    public void SetCenterWhenStatic(bool value)
    {
        centerWhenStatic = value;
        Invalidate();
    }

    private int IconSize => IconGeometry.ItemIconSize(fontScale);
    private int WeatherIconSize => (int)Math.Round(22 * fontScale);
    private int ContinentIconSize => (int)Math.Round(24 * fontScale);
    private Bitmap? buffer;
    private int loop;
    private int textHeight = 16;
    private double offset;
    private int hoverIndex = -1;
    private int hoverCopy;
    private bool showIcons = true;

    /// <summary>Raised when the item under the mouse changes. The rectangle is in screen coordinates.</summary>
    public event Action<NewsItem?, Rectangle>? HoverChanged;
    public event Action<NewsItem>? ItemClicked;

    /// <summary>A weather item (it has a city key but no link) was clicked.</summary>
    public event Action<NewsItem>? WeatherClicked;
    public event Action<NewsItem>? HazardClicked;

    /// <summary>Right mouse button released over the strip (used to open the settings).</summary>
    public event Action<NewsItem?>? ContextClicked;

    /// <summary>The pulsing live button at the right end of the bar was clicked.</summary>
    public event Action? LiveClicked;

    public TickerCanvas()
    {
        // No OptimizedDoubleBuffer: the frame is composed in our own alpha bitmap and copied once.
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.OptimizedDoubleBuffer, false);
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.List;
        AccessibleName = Loc.T("app.name") + " news ticker";
        BackColor = Color.Black;
    }

    /// <summary>
    /// Colours of the strip. <paramref name="surfaceIsDark"/> tells which side of the contrast the text is on
    /// (used to pick readable up/down colours and favicon treatment).
    /// </summary>
    public void SetLook(Color title, Color source, Color hover, Color hoverText, bool surfaceIsDark)
    {
        lookTimer.Stop();   // a smooth change in progress is replaced by this look
        SetLookNow(title, source, hover, hoverText, surfaceIsDark);
    }

    private void SetLookNow(Color title, Color source, Color hover, Color hoverText, bool surfaceIsDark)
    {
        titleColor = title;
        sourceColor = source;
        hoverOverlay = hover;
        hoverTitleColor = hoverText;
        darkSurface = surfaceIsDark;
        Invalidate();
    }

    // ---- smooth change of the text colours (the automatic colour of transparent bars): about 0.25 s, so the text never snaps ----
    private readonly System.Windows.Forms.Timer lookTimer = new() { Interval = 30 };
    private (Color Title, Color Source, Color Hover, Color HoverText) lookFrom, lookTo;
    private bool lookToDark;
    private int lookStep;
    private const int LookSteps = 8;

    public void SetLookSmooth(Color title, Color source, Color hover, Color hoverText, bool surfaceIsDark)
    {
        if (title == titleColor && source == sourceColor && hover == hoverOverlay && hoverText == hoverTitleColor && surfaceIsDark == darkSurface) return;
        lookFrom = (titleColor, sourceColor, hoverOverlay, hoverTitleColor);
        lookTo = (title, source, hover, hoverText);
        lookToDark = surfaceIsDark;
        lookStep = 0;
        if (!lookTimerWired) { lookTimer.Tick += (_, _) => LookTick(); lookTimerWired = true; }
        lookTimer.Start();
    }

    private bool lookTimerWired;

    private static Color Lerp(Color a, Color b, double t) => Color.FromArgb(
        (int)Math.Round(a.A + (b.A - a.A) * t), (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));

    private void LookTick()
    {
        lookStep++;
        var t = Math.Min(1.0, lookStep / (double)LookSteps);
        var last = lookStep >= LookSteps;
        SetLookNow(Lerp(lookFrom.Title, lookTo.Title, t), Lerp(lookFrom.Source, lookTo.Source, t), Lerp(lookFrom.Hover, lookTo.Hover, t), Lerp(lookFrom.HoverText, lookTo.HoverText, t), last ? lookToDark : darkSurface);
        if (last) lookTimer.Stop();
    }

    private bool textShadow;

    /// <summary>A soft shadow behind the text (a second help on a busy background).</summary>
    public void SetTextShadow(bool value)
    {
        if (textShadow == value) return;
        textShadow = value;
        Invalidate();
    }

    private static double Luma(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;

    private void DrawText(Graphics g, string text, Font font, Color color, float x, float y)
    {
        if (textShadow)
        {
            using var shadow = new SolidBrush(Luma(color) > 0.5 ? Color.FromArgb(150, 0, 0, 0) : Color.FromArgb(150, 255, 255, 255));
            g.DrawString(text, font, shadow, x + 1, y + 1, TextFormat);
        }
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, x, y, TextFormat);
    }

    private void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect, StringFormat format)
    {
        if (textShadow)
        {
            using var shadow = new SolidBrush(Luma(color) > 0.5 ? Color.FromArgb(150, 0, 0, 0) : Color.FromArgb(150, 255, 255, 255));
            g.DrawString(text, font, shadow, new RectangleF(rect.X + 1, rect.Y + 1, rect.Width, rect.Height), format);
        }
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, rect, format);
    }

    /// <summary>Opaque fill behind the content (e.g. the red breaking-news state). null = transparent background.</summary>
    public void SetFill(Color? fill)
    {
        solidFill = fill;
        Invalidate();
    }

    /// <summary>Seconds into the breaking-news intro animation; a negative value ends it.</summary>
    public void SetAlertIntro(double seconds)
    {
        alertT = seconds >= AlertEnd ? -1 : seconds;
        Invalidate();
    }

    /// <summary>Show the pulsing "live" button (a live video source is available while breaking news is active).</summary>
    public void SetLiveButton(bool visible)
    {
        if (liveVisible == visible) return;
        liveVisible = visible;
        Invalidate();
    }

    /// <summary>Called by the window timer: keeps the live button pulsing even when nothing scrolls.</summary>
    public void TickAnimation()
    {
        if (!liveVisible || SystemInformation.HighContrast) return;
        var now = Environment.TickCount64;
        if (now - lastPulseInvalidate < 60) return;
        lastPulseInvalidate = now;
        Invalidate(LiveRect());
    }

    private Rectangle LiveRect() => new(Width - 122, (Height - 26) / 2, 114, 26);

    /// <summary>Draw a thin vertical line at the right edge (between the two halves of a split bar).</summary>
    public void SetDivider(bool value)
    {
        if (divider == value) return;
        divider = value;
        Invalidate();
    }

    /// <summary>Fade the text out at both ends of the strip.</summary>
    public void SetEdgeFade(bool value)
    {
        if (edgeFade == value) return;
        edgeFade = value;
        Invalidate();
    }

    /// <summary>Draw sources and titles in capitals (breaking news).</summary>
    public void SetUppercase(bool value)
    {
        if (uppercase == value) return;
        uppercase = value;
        BuildLayout();
        Invalidate();
    }

    /// <summary>While true the strip lets mouse hit-tests fall through to the window (used to drag/resize it).</summary>
    public void SetPassThrough(bool value)
    {
        passThrough = value;
        editHint = value;
        Invalidate();
    }

    private const int WM_NCHITTEST = 0x84;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST && passThrough)
        {
            m.Result = new IntPtr(-1); // HTTRANSPARENT
            return;
        }
        base.WndProc(ref m);
    }

    public bool IsMouseInside() => !passThrough && Native.IsPointerOver(this);
    public double GetOffset() => offset;
    public int GetLoopLength() => loop;
    public bool IsScrollable() => loop > ClientSize.Width;

    /// <summary>What is drawn now and where, so that a refresh can keep the reader's place (see <see cref="ScrollAnchor"/>).</summary>
    public (IReadOnlyList<StripEntry> Entries, int Loop, double Offset) CapturePlace() =>
        (entries.Select(e => new StripEntry(ScrollAnchor.IdentityOf(e.Item), e.X, e.Width)).ToArray(), loop, offset);

    public void SetShowIcons(bool value)
    {
        if (showIcons == value) return;
        showIcons = value;
        BuildLayout();
        if (showIcons) RequestIcons();
        Invalidate();
    }

    public void SetItems(IReadOnlyList<NewsItem> newItems)
    {
        items = newItems;
        hoverIndex = -1;
        keyboardIndex = -1;
        AccessibleDescription = string.Join(". ", items.Take(8).Select(x => x.Title));
        BuildLayout();
        if (showIcons) RequestIcons();
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!IsDisposed && Visible && showIcons) RequestIcons();
    }

    private void RequestIcons()
    {
        if (IsDisposed || !Visible || !IsHandleCreated || !showIcons) return;
        foreach (var host in entries.Where(e => e.Item.Kind == NewsItemKind.News).Select(e => e.Host).Where(h => h.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            FaviconCache.Request(host, () =>
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => Invalidate()));
            });
        }
    }

    private int keyboardIndex = -1;

    /// <summary>Arrow keys navigate items; Enter activates the focused headline for keyboard users.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (items.Count == 0) return;
        if (e.KeyCode is Keys.Right or Keys.Down)
        {
            keyboardIndex = (keyboardIndex + 1) % items.Count;
            e.Handled = true;
        }
        else if (e.KeyCode is Keys.Left or Keys.Up)
        {
            keyboardIndex = keyboardIndex <= 0 ? items.Count - 1 : keyboardIndex - 1;
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Enter && keyboardIndex >= 0 && keyboardIndex < items.Count)
        {
            var chosen = items[keyboardIndex];
            if (chosen.Kind == NewsItemKind.Weather) WeatherClicked?.Invoke(chosen);
            else if (chosen.Kind == NewsItemKind.Hazard) HazardClicked?.Invoke(chosen);
            else if (!string.IsNullOrEmpty(chosen.Url)) ItemClicked?.Invoke(chosen);
            e.Handled = true;
        }
        if (e.Handled)
        {
            AccessibleDescription = keyboardIndex >= 0 ? items[keyboardIndex].Title : AccessibleDescription;
            Invalidate();
        }
    }

    /// <summary>Sets the scroll position. It wraps around the loop length, so any value is accepted.</summary>
    public void SetOffset(double value)
    {
        if (!double.IsFinite(value) || !IsScrollable())
        {
            offset = 0;
        }
        else
        {
            value %= loop;
            offset = value < 0 ? value + loop : value;
        }
        Invalidate();
    }

    // Widths of texts: measured once per font and text (the strip is laid out again after every refresh and every change of font or size,
    // and most headlines are the same as in the previous layout). Cleared when it grows too big or the fonts change.
    private static readonly Dictionary<(string Font, float Size, FontStyle Style, string Text), int> MeasureCache = new();
    private static readonly object MeasureGate = new();
    private const int MeasureCacheLimit = 4000;

    private static int Measure(string text, Font font)
    {
        var key = (font.Name, font.Size, font.Style, text);
        // Multiple ticker windows and UI tests share this Graphics instance. GDI+ is not
        // thread-safe: cache and MeasureGraphics must be protected by the same lock.
        lock (MeasureGate)
        {
            if (MeasureCache.TryGetValue(key, out var cached)) return cached;
            var width = (int)Math.Ceiling(MeasureGraphics.MeasureString(text, font, PointF.Empty, TextFormat).Width);
            if (MeasureCache.Count >= MeasureCacheLimit) MeasureCache.Clear();
            MeasureCache[key] = width;
            return width;
        }
    }

    internal static int MeasureCacheCount { get { lock (MeasureGate) return MeasureCache.Count; } }

    /// <summary>Greek capitals are written without accents ("ΕΚΤΑΚΤΗ", not "ΈΚΤΑΚΤΗ").</summary>
    internal static string UpperNoAccents(string text) => Loc.Upper(text);

    private void BuildLayout()
    {
        entries.Clear();
        lock (MeasureGate) textHeight = (int)Math.Ceiling(titleFont.GetHeight(MeasureGraphics));

        var x = 0;
        bool previousHistory=false;
        foreach (var item in items)
        {
            var isQuote = item.Kind == NewsItemKind.Quote;
            var host = !isQuote && Uri.TryCreate(item.Url, UriKind.Absolute, out var uri) ? uri.Host : "";
            bool history=HistoryFeedPresentation.IsHistory(item);
            string label=history?(previousHistory?"":HistoryFeedPresentation.GroupLabel(item)):item.Source;
            previousHistory=history;
            var source = uppercase ? UpperNoAccents(label) : label;
            var title = uppercase ? UpperNoAccents(item.Title) : item.Title;
            var isContinent = item.Kind == NewsItemKind.Continent;
            var sourceWidth = isContinent||source.Length==0 ? 0 : Measure(source + ":", sourceFont);
            var titleWidth = isContinent ? Measure(title, sourceFont) : Measure(title, titleFont);
            var iconWidth = isContinent ? ContinentIconSize + IconGap : item.Kind == NewsItemKind.Weather ? WeatherIconSize + IconGap : showIcons && !isQuote && (!history||source.Length>0) ? IconSize + IconGap : 0;
            var width = iconWidth + sourceWidth + (isContinent||source.Length==0 ? 0 : SourceTitleGap) + titleWidth + ItemGap;
            entries.Add(new Entry(item, host, source, title, x, sourceWidth, width));
            x += width;
        }
        loop = x;
    }

    private int Origin() => IsScrollable() ? 0 : centerWhenStatic ? Math.Max(LeftPad / 2, (Width - (loop - ItemGap)) / 2) : LeftPad;
    private int ScrollPixels() => IsScrollable() ? (int)Math.Round(offset) : 0;

    private Rectangle ItemRect(int index, int copy)
    {
        var e = entries[index];
        var left = Origin() + e.X + copy * loop - ScrollPixels() - HoverPad;
        // Right-to-left: the same layout mirrored, so the items run from the right edge and the strip moves to the right.
        if (Loc.IsRtl) left = Width - (Origin() + e.X + copy * loop - ScrollPixels()) - (e.Width - ItemGap) - HoverPad;
        return new Rectangle(left, 4, e.Width - ItemGap + 2 * HoverPad, Math.Max(1, Height - 8));
    }

    /// <summary>The entry under a point. The entries are in order along the strip, so the candidates are found by a binary search instead of a walk over all of them.</summary>
    internal (int Index, int Copy) HitTest(Point p)
    {
        if (liveVisible && LiveRect().Contains(p)) return (-1, 0);
        if (Loc.IsRtl || entries.Count < 16) return HitTestLinear(p);
        var copies = IsScrollable() ? 2 : 1;
        for (var copy = 0; copy < copies; copy++)
        {
            // r.Left = base + X - HoverPad  <=  p.X  : the last entry with X <= p.X - base + HoverPad, and the one before it (neighbouring rectangles may overlap)
            var x = p.X - (Origin() - ScrollPixels() + copy * loop) + HoverPad;
            var j = LastEntryStartingAtOrBefore(x);
            for (var i = Math.Max(0, j - 1); i <= Math.Max(0, j) && i < entries.Count; i++)
            {
                var r = ItemRect(i, copy);
                if (p.X >= r.Left && p.X < r.Right) return (i, copy);
            }
        }
        return (-1, 0);
    }

    private int LastEntryStartingAtOrBefore(int x)
    {
        int lo = 0, hi = entries.Count - 1, found = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (entries[mid].X <= x) { found = mid; lo = mid + 1; } else hi = mid - 1;
        }
        return found;
    }

    /// <summary>The original walk over every entry (kept for right-to-left, short lists and as the reference in the tests).</summary>
    internal (int Index, int Copy) HitTestLinear(Point p)
    {
        if (liveVisible && LiveRect().Contains(p)) return (-1, 0);
        var copies = IsScrollable() ? 2 : 1;
        for (var copy = 0; copy < copies; copy++)
        {
            for (var i = 0; i < entries.Count; i++)
            {
                var r = ItemRect(i, copy);
                if (p.X >= r.Left && p.X < r.Right) return (i, copy);
            }
        }
        return (-1, 0);
    }

    /// <summary>Call after scrolling: the item under a stationary mouse changes while the strip moves.</summary>
    public void RefreshHoverFromCursor()
    {
        if (!IsMouseInside()) { SetHover(-1, 0); return; }
        var (index, copy) = HitTest(PointToClient(Cursor.Position));
        SetHover(index, copy);
    }

    private void SetHover(int index, int copy)
    {
        if (index == hoverIndex && (index < 0 || copy == hoverCopy)) return;
        hoverIndex = index;
        hoverCopy = copy;

        var clickable = index >= 0 && (!string.IsNullOrEmpty(entries[index].Item.Url) || entries[index].Item.Breaking || entries[index].Item.Kind is NewsItemKind.Weather or NewsItemKind.Hazard && !string.IsNullOrEmpty(entries[index].Item.Key));
        Cursor = clickable ? Cursors.Hand : Cursors.Default;
        Invalidate();

        if (index >= 0) HoverChanged?.Invoke(entries[index].Item, RectangleToScreen(ItemRect(index, copy)));
        else HoverChanged?.Invoke(null, Rectangle.Empty);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(-1, 0);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseInside()) { SetHover(-1, 0); return; }
        var (index, copy) = HitTest(e.Location);
        SetHover(index, copy);
        if (liveVisible && LiveRect().Contains(e.Location)) Cursor = Cursors.Hand;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Right)
        {
            ContextClicked?.Invoke(hoverIndex >= 0 && hoverIndex < entries.Count ? entries[hoverIndex].Item : null);
            return;
        }
        if (e.Button == MouseButtons.Left && liveVisible && LiveRect().Contains(e.Location))
        {
            LiveClicked?.Invoke();
            return;
        }
        if (e.Button != MouseButtons.Left || hoverIndex < 0 || hoverIndex >= entries.Count) return;
        var item = entries[hoverIndex].Item;
        if (item.Kind == NewsItemKind.Weather)
        {
            if (!string.IsNullOrEmpty(item.Key)) WeatherClicked?.Invoke(item);
            return;
        }
        if (item.Kind == NewsItemKind.Hazard && !string.IsNullOrEmpty(item.Key) && HazardClicked is not null)
        {
            HazardClicked.Invoke(item);       // the detail card; its link opens the official page
            return;
        }
        if (item.Kind == NewsItemKind.Continent) return;
        // An alert without a link (severe weather, price limit) is clickable too: the click dismisses it.
        if (!string.IsNullOrEmpty(item.Url) || item.Breaking) ItemClicked?.Invoke(item);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // Everything is painted in OnPaint.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;
        ComposeFrame(e.ClipRectangle);
        // Copy, don't blend: the alpha channel of the frame goes to the window as it is.
        e.Graphics.CompositingMode = CompositingMode.SourceCopy;
        e.Graphics.DrawImageUnscaled(buffer!, 0, 0);
    }

    /// <summary>The current frame with its alpha channel, for the snapshot switch. The returned bitmap is a copy.</summary>
    internal Bitmap RenderFrame()
    {
        ComposeFrame();
        return new Bitmap(buffer!);
    }

    /// <summary>Internal regression aid for dirty rectangle alpha rendering.</summary>
    internal Bitmap RenderPartialFrameForTest(Rectangle rect)
    {
        ComposeFrame(rect);
        return new Bitmap(buffer!);
    }

    private int partialFrameCount;
    private long renderedFrames;
    internal int PartialFrameCount => partialFrameCount;
    internal long RenderedFrames => Interlocked.Read(ref renderedFrames);

    /// <summary>Renders only an invalidated region when safe, or the whole frame for alpha fades/shape effects.</summary>
    private void ComposeFrame(Rectangle? dirty = null)
    {
        Interlocked.Increment(ref renderedFrames);
        var resized = buffer is null || buffer.Width != Width || buffer.Height != Height;
        if (resized)
        {
            buffer?.Dispose();
            buffer = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        }
        var partial = !resized && dirty is { } region && region.Width > 0 && region.Height > 0 &&
                      region.Width * 2 < Width && !edgeFade && OutlineRadius == 0 && !divider;

        // The resize branch above allocates the buffer whenever it was null.
        var frame = buffer ?? throw new InvalidOperationException("Frame buffer was not allocated.");
        using (var g = Graphics.FromImage(frame))
        {
            if (partial)
            {
                g.SetClip(dirty!.Value);
                using var fill = new SolidBrush(FillColor());
                g.FillRectangle(fill, dirty.Value);
                partialFrameCount++;
            }
            else g.Clear(FillColor());
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            DrawContent(g);
            if (liveVisible && alertT < 0) DrawLiveButton(g);
            if (toastText is not null && Environment.TickCount64 < toastUntil) DrawToast(g);
        }

        if (edgeFade && !editHint && IsScrollable() && solidFill is null) ApplyEdgeFade(frame);

        if (OutlineRadius > 0)
        {
            using var g3 = Graphics.FromImage(frame);
            g3.SmoothingMode = SmoothingMode.AntiAlias;
            using var outline = RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), OutlineRadius);
            using var outlinePen = new Pen(Color.FromArgb(120, titleColor), 1.2f);
            g3.DrawPath(outlinePen, outline);
        }

        if (divider)
        {
            using var g2 = Graphics.FromImage(frame);
            using var pen = new Pen(Color.FromArgb(110, titleColor), 1f);
            g2.DrawLine(pen, Width - 1, 8, Width - 1, Height - 8);
        }
    }

    private string? toastText;
    private long toastUntil;

    /// <summary>A short message in the middle of the bar (about 2 seconds), e.g. "saved to read later".</summary>
    public void ShowToast(string text)
    {
        toastText = text;
        toastUntil = Environment.TickCount64 + 2000;
        Invalidate();
    }

    private void DrawToast(Graphics g)
    {
        var font = toastFont ??= new Font("Segoe UI Semibold", 10f);
        var size = g.MeasureString(toastText!, font);
        var rect = new RectangleF((Width - size.Width) / 2f - 14, (Height - size.Height) / 2f - 3, size.Width + 28, size.Height + 6);
        using var path = RoundedRect(Rectangle.Round(rect), 8);
        using var back = new SolidBrush(Color.FromArgb(235, 24, 24, 28));
        g.FillPath(back, path);
        using var text = new SolidBrush(Color.White);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(toastText!, font, text, rect, center);
    }

    private Color FillColor()
    {
        if (solidFill is not { } c) return Color.Transparent;
        // The red fades in during the first 0.4 s of the intro.
        var a = alertT >= 0 ? Math.Clamp(alertT / 0.4, 0, 1) : 1;
        return Color.FromArgb((int)(c.A * a), c);
    }

    private static double Ease(double x) => 1 - Math.Pow(1 - Math.Clamp(x, 0, 1), 3);

    /// <summary>
    /// The intro: from the middle of the bar the app icon grows, then fades while the words "BREAKING NEWS" appear and
    /// fade; only after that the red ticker with the urgent headlines shows.
    /// </summary>
    private void DrawAlertIntro(Graphics g)
    {
        var cx = Width / 2f;
        var cy = Height / 2f;

        // The rectangular icon uses the whole height of the bar (2 px margin) and four times that in width.
        var (iconW, iconH) = IconGeometry.IntroSize(Width, Height);

        // expanding rounded rectangle behind the icon (same proportions, so it reads as the icon's echo)
        var ringT = (alertT - 0.15) / 1.1;
        if (ringT is > 0 and < 1)
        {
            var grow = (float)(Ease(ringT) * 1.6);
            var rw = iconW * (1 + grow);
            var rh = iconH * (1 + grow);
            using var ringPath = AppIconArt.RoundedBox(new RectangleF(cx - rw / 2, cy - rh / 2, rw, rh), AppIconArt.WideCornerRadius((int)rw, (int)rh));
            using var ring = new Pen(Color.FromArgb((int)(180 * (1 - ringT)), Color.White), 2f);
            g.DrawPath(ring, ringPath);
        }

        // the app icon, growing from the centre
        var iconAlpha = alertT < 1.5 ? 1.0 : 1 - (alertT - 1.5) / 0.6;
        if (iconAlpha > 0)
        {
            // Drawn once at the final pixel size and only ever scaled down while it grows: crisp at every DPI.
            if (alertIcon is null || alertIcon.Height != iconH || alertIcon.Width != iconW)
            {
                alertIcon?.Dispose();
                alertIcon = AppIconArt.RenderWide(iconW, iconH);
            }
            var k = (float)(0.15 + Ease((alertT - 0.15) / 0.9) * 0.85);
            var w = iconW * k;
            var h = iconH * k;
            var rect = new RectangleF(cx - w / 2, cy - h / 2, w, h);
            using var attrs = new ImageAttributes();
            attrs.SetColorMatrix(new ColorMatrix { Matrix33 = (float)Math.Clamp(iconAlpha, 0, 1) });
            g.DrawImage(alertIcon, Rectangle.Round(rect), 0, 0, alertIcon.Width, alertIcon.Height, GraphicsUnit.Pixel, attrs);
        }

        // the words
        var textAlpha = alertT < 3.1 ? (alertT - 1.7) / 0.5 : 1 - (alertT - 3.1) / 0.4;
        textAlpha = Math.Clamp(textAlpha, 0, 1);
        if (textAlpha > 0)
        {
            var font = alertTextFont ??= new Font("Segoe UI", 15f, FontStyle.Bold);
            using var brush = new SolidBrush(Color.FromArgb((int)(255 * textAlpha), Color.White));
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(UpperNoAccents(Loc.T("breaking.title") + "  ·  " + Loc.T("breaking.now")), font, brush, new RectangleF(0, 0, Width, Height), center);
        }
    }

    private void DrawLiveButton(Graphics g)
    {
        var r = LiveRect();
        using (var path = RoundedRect(r, 13))
        using (var back = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Highlight : Color.FromArgb(240, 255, 255, 255)))
            g.FillPath(back, path);

        // the dot pulses so the button catches the eye without taking over
        var pulse = 0.55 + 0.45 * Math.Sin(Environment.TickCount64 / 260.0);
        using (var dot = new SolidBrush(SystemInformation.HighContrast ? SystemColors.HighlightText : Color.FromArgb((int)(255 * pulse), 200, 20, 20)))
            g.FillEllipse(dot, r.X + 12, r.Y + r.Height / 2f - 5, 10, 10);

        var font = liveButtonFont ??= new Font("Segoe UI", 9f, FontStyle.Bold);
        using var text = new SolidBrush(SystemInformation.HighContrast ? SystemColors.HighlightText : Color.FromArgb(185, 20, 20));
        using var left = new StringFormat { LineAlignment = StringAlignment.Center };
        g.DrawString(UpperNoAccents(Loc.T("live.button")), font, text, new RectangleF(r.X + 28, r.Y, r.Width - 30, r.Height), left);
    }

    private void DrawContent(Graphics g)
    {
        if (alertT >= 0 && alertT < AlertContentAt)
        {
            DrawAlertIntro(g);
            return;
        }
        if (editHint)
        {
            using var pen = new Pen(titleColor) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
            using var brush = new SolidBrush(titleColor);
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Loc.T("hint.edit"), titleFont, brush, ClientRectangle, center);
            return;
        }
        if (entries.Count == 0) return;

        var y = (Height - textHeight) / 2f;
        var copies = IsScrollable() ? 2 : 1;
        for (var copy = 0; copy < copies; copy++)
        {
            // start at the first entry whose right end is inside the window (binary search) and stop at the first one that starts after it
            var baseLeft = Origin() + copy * loop - ScrollPixels();
            var first = Loc.IsRtl ? 0 : Math.Max(0, LastEntryStartingAtOrBefore(-baseLeft) - 1);
            for (var i = first; i < entries.Count; i++)
            {
                var entry = entries[i];
                var left = baseLeft + entry.X;
                if (left > Width) { if (!Loc.IsRtl) break; continue; }
                if (left + entry.Width < 0) continue;
                DrawEntry(g, entry, left, y, i == hoverIndex && copy == hoverCopy, ItemRect(i, copy));
            }
        }
    }

    private Color TrendColor(int trend)
    {
        if (SystemInformation.HighContrast) return titleColor; // signed text remains visible
        if (trend > 0) return darkSurface ? Color.FromArgb(110, 222, 142) : Color.FromArgb(18, 130, 60);
        if (trend < 0) return darkSurface ? Color.FromArgb(255, 112, 112) : Color.FromArgb(190, 28, 28);
        return titleColor;
    }

    private void DrawEntry(Graphics g, Entry entry, int left, float textY, bool hovered, Rectangle highlight)
    {
        if (hovered)
        {
            using var path = RoundedRect(highlight, 6);
            using var brush = new SolidBrush(hoverOverlay);
            g.FillPath(brush, path);
        }

        var isQuote = entry.Item.Kind == NewsItemKind.Quote;
        if (Loc.IsRtl)
        {
            DrawEntryRtl(g, entry, left, textY, hovered, isQuote);
            return;
        }
        float x = left;
        if (entry.Item.Kind == NewsItemKind.Continent)
        {
            HazardIcons.DrawContinent(g, new Rectangle(left, (Height - ContinentIconSize) / 2, ContinentIconSize, ContinentIconSize), (Continent)entry.Item.Icon);
            x += ContinentIconSize + IconGap;
            DrawText(g, entry.Title, sourceFont, titleColor, x, textY);
            return;
        }
        if (entry.Item.Kind == NewsItemKind.Weather)
        {
            WeatherIcons.Draw(g, new Rectangle(left, (Height - WeatherIconSize) / 2, WeatherIconSize, WeatherIconSize), entry.Item.Icon, darkSurface);
            x += WeatherIconSize + IconGap;
        }
        else if (showIcons && !isQuote && (!HistoryFeedPresentation.IsHistory(entry.Item)||entry.Source.Length>0))
        {
            DrawIcon(g, entry, new Rectangle(left, (Height - IconSize) / 2, IconSize, IconSize));
            x += IconSize + IconGap;
        }

        if(entry.Source.Length>0)
        {
            DrawText(g, entry.Source + ":", sourceFont, sourceColor, x, textY);
            x += entry.SourceWidth + SourceTitleGap;
        }

        var color = isQuote ? TrendColor(entry.Item.Trend) : hovered ? hoverTitleColor : titleColor;
        DrawText(g, entry.Title, titleFont, color, x, textY);
    }

    /// <summary>Mirrored entry: the icon is at the right end, then the source, then the title towards the left.</summary>
    private void DrawEntryRtl(Graphics g, Entry entry, int logicalLeft, float textY, bool hovered, bool isQuote)
    {
        var contentWidth = entry.Width - ItemGap;
        var x = (float)(Width - logicalLeft); // right edge of the entry
        if (entry.Item.Kind == NewsItemKind.Continent)
        {
            HazardIcons.DrawContinent(g, new Rectangle((int)x - ContinentIconSize, (Height - ContinentIconSize) / 2, ContinentIconSize, ContinentIconSize), (Continent)entry.Item.Icon);
            x -= ContinentIconSize + IconGap;
            DrawText(g, entry.Title, sourceFont, titleColor, new RectangleF(x - contentWidth, textY, contentWidth, textHeight + 2), TextFormatRtl);
            return;
        }
        var isWeather = entry.Item.Kind == NewsItemKind.Weather;
        var iconSize = isWeather ? WeatherIconSize : IconSize;
        var hasIcon = isWeather || showIcons && !isQuote && (!HistoryFeedPresentation.IsHistory(entry.Item)||entry.Source.Length>0);
        if (hasIcon)
        {
            var iconRect = new Rectangle((int)x - iconSize, (Height - iconSize) / 2, iconSize, iconSize);
            if (isWeather) WeatherIcons.Draw(g, iconRect, entry.Item.Icon, darkSurface);
            else DrawIcon(g, entry, iconRect);
            x -= iconSize + IconGap;
        }

        var sourceWidth = entry.SourceWidth;
        int sourceGap=entry.Source.Length>0?SourceTitleGap:0;
        if(entry.Source.Length>0)
            DrawText(g, entry.Source + ":", sourceFont, sourceColor, new RectangleF(x - sourceWidth - 4, textY, sourceWidth + 8, textHeight + 2), TextFormatRtl);
        x -= sourceWidth + sourceGap;

        var titleWidth = Math.Max(10, contentWidth - (hasIcon ? iconSize + IconGap : 0) - sourceWidth - sourceGap);
        var color = isQuote ? TrendColor(entry.Item.Trend) : hovered ? hoverTitleColor : titleColor;
        DrawText(g, entry.Title, titleFont, color, new RectangleF(x - titleWidth - 4, textY, titleWidth + 8, textHeight + 2), TextFormatRtl);
    }

    private void DrawIcon(Graphics g, Entry entry, Rectangle rect)
    {
        if(HistoryFeedPresentation.IsHistory(entry.Item))
        {
            int pad=Math.Max(1,rect.Width/8);
            var body=Rectangle.Inflate(rect,-pad,-pad);
            if(body.Width>3&&body.Height>3)
            {
                using var pen=new Pen(sourceColor,Math.Max(1f,rect.Width/16f));
                g.DrawRectangle(pen,body.X,body.Y+1,body.Width-1,body.Height-2);
                int y=body.Top+Math.Max(2,body.Height/3);
                g.DrawLine(pen,body.Left,y,body.Right-1,y);
                g.DrawLine(pen,body.Left+body.Width/3,body.Top,body.Left+body.Width/3,body.Top+2);
                g.DrawLine(pen,body.Left+body.Width*2/3,body.Top,body.Left+body.Width*2/3,body.Top+2);
            }
            return;
        }
        if (entry.Item.Kind == NewsItemKind.Hazard)
        {
            var (kind, level) = HazardText.DecodeIcon(entry.Item.Icon);
            HazardIcons.Draw(g, rect, kind, level);
            return;
        }
        if (entry.Host.Length > 0 && FaviconCache.TryDraw(g, entry.Host, darkSurface, rect)) return;

        var name = entry.Item.Source;
        var hash = 0;
        foreach (var ch in name) hash = (hash * 31 + ch) & 0x7fffffff;
        using var brush = new SolidBrush(BadgeColors[hash % BadgeColors.Length]);
        // A rounded rectangle, never a circle: the letter gets the whole square.
        using (var badge = AppIconArt.RoundedBox(rect, Math.Max(2f, rect.Width * 0.22f)))
            g.FillPath(brush, badge);

        var letter = name.FirstOrDefault(char.IsLetterOrDigit);
        if (letter != default)
        {
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(char.ToUpperInvariant(letter).ToString(), badgeFont, Brushes.White, rect, center);
        }
    }

    /// <summary>Multiplies the pixels near the left and right end by a ramp 0..1 (the frame is premultiplied, so this is a true fade).</summary>
    private static void ApplyEdgeFade(Bitmap bmp)
    {
        var fade = Math.Min(FadeWidth, bmp.Width / 3);
        if (fade < 4) return;
        FadeRegion(bmp, new Rectangle(0, 0, fade, bmp.Height), leftEdge: true);
        FadeRegion(bmp, new Rectangle(bmp.Width - fade, 0, fade, bmp.Height), leftEdge: false);
    }

    private static readonly Dictionary<int, float[]> FadeRamps = new();

    /// <summary>The factor of every pixel column of an edge, from 0 at the outer end: computed once per width (it was computed for every pixel of every frame).</summary>
    private static float[] FadeRamp(int width)
    {
        lock (FadeRamps)
        {
            if (FadeRamps.TryGetValue(width, out var ramp)) return ramp;
            if (FadeRamps.Count >= 64) FadeRamps.Clear();
            ramp = new float[width];
            for (var x = 0; x < width; x++) { var t = (x + 0.5f) / width; ramp[x] = t * t; }
            return FadeRamps[width] = ramp;
        }
    }

    private static void FadeRegion(Bitmap bmp, Rectangle area, bool leftEdge)
    {
        var ramp = FadeRamp(area.Width);
        var data = bmp.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            // Copy row by row, only the width of the region: the last row of the bitmap has no bytes after it.
            var rowBytes = area.Width * 4;
            var row = System.Buffers.ArrayPool<byte>.Shared.Rent(rowBytes);
            try
            {
            for (var y = 0; y < area.Height; y++)
            {
                var rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
                Marshal.Copy(rowPtr, row, 0, rowBytes);
                for (var x = 0; x < area.Width; x++)
                {
                    var factor = leftEdge ? ramp[x] : ramp[area.Width - 1 - x];   // 0 at the outer end of the strip, 1 at the inner end, gentle start
                    var i = x * 4;
                    row[i] = (byte)(row[i] * factor);
                    row[i + 1] = (byte)(row[i + 1] * factor);
                    row[i + 2] = (byte)(row[i + 2] * factor);
                    row[i + 3] = (byte)(row[i + 3] * factor);
                }
                Marshal.Copy(row, 0, rowPtr, rowBytes);
            }
            }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(row); }
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lookTimer.Stop();
            lookTimer.Dispose();
            titleFont.Dispose();
            sourceFont.Dispose();
            badgeFont.Dispose();
            toastFont?.Dispose();
            alertTextFont?.Dispose();
            liveButtonFont?.Dispose();
            buffer?.Dispose();
            alertIcon?.Dispose();
        }
        base.Dispose(disposing);
    }
}
