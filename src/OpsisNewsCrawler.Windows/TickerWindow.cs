using OpsisNewsCrawler.Core;
using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;

namespace OpsisNewsCrawler.Windows;

public sealed class TickerWindow : Form
{
    /// <summary>Frames composed by both strips, for the opt-in performance dashboard.</summary>
    public long RenderedFrames => canvas.RenderedFrames + canvasB.RenderedFrames;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private int TickerHeight { get; set; } = 42;

    /// <summary>The height of the strip in pixels (42 normally); text and icons grow and shrink with it.</summary>
    public void SetBarHeight(int height)
    {
        height = Math.Clamp(height, 24, 200);
        if (height == TickerHeight) return;
        TickerHeight = height;
        var scale = height / 42f;
        canvas.SetFontScale(scale);
        canvasB.SetFontScale(scale);
        Height = height;
        if (position == TickerPosition.Custom)
        {
            MinimumSize = editMode ? new Size(200, height) : Size.Empty;
            MaximumSize = editMode ? new Size(0, height) : Size.Empty;
        }
        Reposition();
    }

    /// <summary>Font and size (percent) of the text of this bar.</summary>
    public void SetTextStyle(string? family, int percent)
    {
        canvas.SetTextStyle(family, percent);
        canvasB.SetTextStyle(family, percent);
    }

    public void SetCenterWhenStatic(bool value)
    {
        canvas.SetCenterWhenStatic(value);
        canvasB.SetCenterWhenStatic(value);
    }

    private bool desktopLayer;
    private Rectangle lastLoggedIntegrated;

    /// <summary>True: the bar lies on the desktop, below all other windows. False (normal): always on top.</summary>
    public void SetDesktopLayer(bool value)
    {
        desktopLayer = value;
        TopMost = !value;
        if (value && IsHandleCreated) Native.SendToBottom(Handle);
    }
    private const int HoverPreviewDelayMs = 400;
    private const double SpeedWheelStep = 10;

    private readonly TickerCanvas canvas = new();
    private readonly TickerCanvas canvasB = new() { Visible = false };
    private bool split;
    private readonly Stopwatch alertClock = new();
    private bool breaking;
    private static readonly Color BreakingRed = Color.FromArgb(255, 188, 22, 28);
    // Low-end PCs (Opsis hardware tier "Low"): scroll at ~30 fps instead of ~66 fps and poll the taskbar every ~90 ms instead
    // of 30 ms. The scroll is time based (see ScrollTicker), so the speed the user sees does not change.
    private static bool lowPower;
    private static event Action? PowerChanged;
    public static bool LowPower
    {
        get => lowPower;
        set { if (lowPower == value) return; lowPower = value; PowerChanged?.Invoke(); }
    }
    /// <summary>The performance profile changed (any tier, not only Low): every bar takes its scroll step and its taskbar polling from it.</summary>
    public static void RaisePerformanceChanged() => PowerChanged?.Invoke();

    private void ApplyPowerProfile()
    {
        var profile = PerformanceProfile.Current;
        scrollTimer.Interval = profile.ScrollIntervalMs;
        taskbarTimer.Interval = profile.TaskbarPollMs;
    }

    private readonly System.Windows.Forms.Timer scrollTimer = new() { Interval = 15 };
    private readonly System.Windows.Forms.Timer focusTimer = new() { Interval = 250 };
    private readonly System.Windows.Forms.Timer hoverTimer = new() { Interval = HoverPreviewDelayMs };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly TickerState state;
    private readonly Func<IntPtr, bool> hostWindowDetector;
    private ArticlePreviewForm? preview;
    private NewsItem? pendingHoverItem;
    private Rectangle pendingHoverRect;
    private readonly ScrollStepper stepper = new();
    private bool pausedByForeground;
    private bool manuallyPaused;
    private bool running;
    private double scrollSpeed = 60;
    private TickerPosition position = TickerPosition.BottomTaskbar;
    private readonly System.Windows.Forms.Timer taskbarTimer = new() { Interval = 30 };
    private Rectangle customBounds;
    private bool editMode;
    private bool appBarRegistered;
    private bool autoHide;
    private int taskbarTick;
    private bool hiddenByTaskbar;      // the taskbar auto-hides and is hidden right now: a bar inside it hides with it
    /// <summary>True while this bar is hidden because its (auto-hiding) taskbar is hidden.</summary>
    public bool HiddenByTaskbar => hiddenByTaskbar;
    /// <summary>Raised when <see cref="HiddenByTaskbar"/> changes.</summary>
    public event Action? HiddenByTaskbarChanged;
    private bool hiddenByFullscreen;   // another app is fullscreen
    private bool fullscreenObserved;
    private IntPtr observedTaskbar;
    private int measurementGeneration;
    private int animToY = int.MinValue, animFromY;
    private long animStartMs;
    private string themeModeName = "system";
    private string colorMode = "theme";
    private string backdropStyle = "acrylic";
    private (IntPtr Handle, string Style, int Tint, int Alpha)? appliedBackdrop;

    private void ApplyBackdrop(string style, Color tint, int alpha)
    {
        if (!IsHandleCreated) return;
        var next = (Handle, style, tint.ToArgb(), alpha);
        if (appliedBackdrop == next) return;
        if (Native.SetBackdrop(Handle, style, tint, alpha)) appliedBackdrop = next;
    }
    private Color customColor = Color.FromArgb(0x4A, 0x90, 0xD9);

    public event Action? RefreshRequested;

    /// <summary>The user finished dragging/resizing the strip in edit mode (new bounds in screen coordinates).</summary>
    public event Action<Rectangle>? PlacementEdited;

    /// <summary>The user pressed the pulsing live button (breaking news with a live source).</summary>
    public event Action? LiveRequested;

    /// <summary>The user clicked an article (it was opened in the browser).</summary>
    public event Action<NewsItem>? ItemOpened;

    /// <summary>A city of the weather line was clicked: the item and the bounds of this bar.</summary>
    public event Action<NewsItem, Rectangle>? WeatherRequested;
    public event Action<NewsItem, Rectangle>? HazardRequested;

    /// <summary>The user Ctrl+clicked an article: save it to the read-later list.</summary>
    public event Action<NewsItem>? ItemSaveRequested;

    /// <summary>Mark an article as read from its context menu.</summary>
    public event Action<NewsItem>? ItemMarkReadRequested;

    /// <summary>The user says an urgent headline is not breaking news, or mutes its source / topic (the engine adapts locally).</summary>
    public event Action<NewsItem, BreakingFeedbackKind>? BreakingFeedbackRequested;

    /// <summary>Shows a short message on the bar.</summary>
    public void ShowToast(string text)
    {
        canvas.ShowToast(text);
        if (canvasB.Visible) canvasB.ShowToast(text);
        // one timer for all messages (a new timer per message was created and thrown away every time)
        toastTimer.Stop();
        toastTimer.Start();
    }

    private readonly System.Windows.Forms.Timer toastTimer = CreateToastTimer();

    private static System.Windows.Forms.Timer CreateToastTimer() => new() { Interval = 2100 };

    private void OnToastTimer()
    {
        toastTimer.Stop();
        if (!IsDisposed) { canvas.Invalidate(); canvasB.Invalidate(); }
    }

    /// <summary>The user right-clicked the strip and wants the settings.</summary>
    public event Action? SettingsRequested;

    /// <summary>Raised when the user changes the speed with the mouse wheel (pixels per second).</summary>
    public event Action<double>? ScrollSpeedChanged;

    /// <summary>The wheel was turned over the second half of a split bar (pixels per second).</summary>
    public event Action<double>? ScrollSpeedBChanged;

    /// <summary>Pause scrolling while another application's window is in the foreground.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool PauseOnForeground { get; set; } = true;

    /// <summary>Sit above the taskbar (true) or at the very bottom of the screen (false).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool FollowTaskbar { get; set; } = true;

    /// <summary>Stop scrolling while the mouse is over the ticker.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool PauseOnHover { get; set; } = true;

    /// <summary>Show the article card when the mouse rests on a news item.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowPreview { get; set; } = true;

    /// <summary>Show the source icon in front of every news item.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowIcons
    {
        get => showIcons;
        set
        {
            showIcons = value;
            canvas.SetShowIcons(value);
            canvasB.SetShowIcons(value);
        }
    }

    /// <summary>Scroll speed in pixels per second.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    private double scrollSpeedB;

    /// <summary>Speed of the second half of a split bar; 0 = the same as <see cref="ScrollSpeed"/>.</summary>
    public double ScrollSpeedB
    {
        get => scrollSpeedB;
        set => scrollSpeedB = value <= 0 ? 0 : Math.Clamp(value, AppConfig.MinScrollSpeed, AppConfig.MaxScrollSpeed);
    }

    public double ScrollSpeed
    {
        get => scrollSpeed;
        set => scrollSpeed = Math.Clamp(value, AppConfig.MinScrollSpeed, AppConfig.MaxScrollSpeed);
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsPausedByForeground => pausedByForeground;

    /// <summary>Bottom/Top only: reserve the strip so maximized windows stop at its edge (Windows AppBar).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ReserveSpace { get; set; }

    /// <summary>Taskbar-integrated mode: distance of the strip from the left end of the taskbar.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int TaskbarLeftOffset { get; set; } = 420;

    /// <summary>Taskbar-integrated mode: distance of the strip from the right end of the taskbar.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int TaskbarRightOffset { get; set; } = 330;

    /// <summary>Fade the text out at both ends of the strip.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool EdgeFade
    {
        get => edgeFade;
        set
        {
            edgeFade = value;
            ApplyEdgeFadeToCanvases();
        }
    }

    private bool edgeFade;
    private string shape = "rect";

    // A pill has round ends: the text always fades out there so nothing is cut off by the curve.
    private void ApplyEdgeFadeToCanvases()
    {
        var fade = edgeFade || shape == "pill";
        canvas.SetEdgeFade(fade);
        canvasB.SetEdgeFade(fade);
    }

    /// <summary>The desktop bar: same glass as the Opsis DeskStrip (blur behind + a dark 40 % tint) instead of the theme material.</summary>
    public bool MatchDeskStrip { get; set; }

    /// <summary>The outline of the bar: "rect", "rounded" or "pill" (the window is clipped to the shape).</summary>
    public void SetShape(string value)
    {
        var changed = shape != (value is "rounded" or "pill" ? value : "rect");
        shape = value is "rounded" or "pill" ? value : "rect";
        ApplyEdgeFadeToCanvases();
        ApplyShapeRegion();
        if (changed && IsHandleCreated && Visible) Reposition();   // the margin of a full-width bar changes with the shape
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private void ApplyShapeRegion()
    {
        // "rounded": the corners are cut by Windows itself (DWM, anti-aliased, 8 px) - a GDI Region clips the backdrop with jagged edges.
        // "pill": a Region (DWM has no capsule), the border is drawn anti-aliased by the canvas.
        var outline = shape == "rect" || split ? 0 : shape == "pill" ? Height / 2 : Math.Min(8, Height / 2);
        if (canvas.OutlineRadius != outline) { canvas.OutlineRadius = outline; canvas.Invalidate(); }
        if (!IsHandleCreated) return;
        var pref = shape == "rounded" && !split ? 2 /*DWMWCP_ROUND*/ : 1 /*DWMWCP_DONOTROUND*/;
        try { DwmSetWindowAttribute(Handle, 33 /*DWMWA_WINDOW_CORNER_PREFERENCE*/, ref pref, sizeof(int)); } catch (Exception) { }
        var old = Region;
        if (shape != "pill" || split || Width < 20 || Height < 10)
        {
            Region = null;
        }
        else
        {
            var radius = shape == "pill" ? Height / 2 : Math.Min(14, Height / 2);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            var d = radius * 2;
            path.AddArc(0, 0, d, d, 180, 90);
            path.AddArc(Width - d, 0, d, d, 270, 90);
            path.AddArc(Width - d, Height - d, d, d, 0, 90);
            path.AddArc(0, Height - d, d, d, 90, 90);
            path.CloseFigure();
            Region = new Region(path);
        }
        old?.Dispose();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (shape == "pill") ApplyShapeRegion();
    }

    /// <summary>Taskbar-integrated mode: find the empty part of the taskbar by itself instead of using the offsets.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool TaskbarAutoDetect { get; set; } = true;

    private (int Left, int Right)? measuredSpan;
    private bool spanMeasured;
    private Task<TaskbarMetrics.Measurement>? measurementTask;
    private int measurementTaskGeneration;
    private bool integratedFallback;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsEditMode => editMode;

    private bool showIcons = true;

    public TickerWindow(TickerState state, Func<IntPtr, bool>? hostWindowDetector = null)
    {
        this.state = state;
        this.hostWindowDetector = hostWindowDetector ?? (_ => false);

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Height = TickerHeight;
        Text = "Opsis News Crawler";
        Icon = AppIcon.Get();
        Controls.Add(canvas);
        Controls.Add(canvasB);
        Resize += (_, _) => LayoutCanvases();

        canvas.LiveClicked += () => LiveRequested?.Invoke();
        foreach (var c in new[] { canvas, canvasB })
        {
            c.HoverChanged += OnHoverChanged;
            c.WeatherClicked += item => WeatherRequested?.Invoke(item, Bounds);
            c.HazardClicked += item => HazardRequested?.Invoke(item, Bounds);
            c.ItemClicked += async item =>
            {
                if ((ModifierKeys & Keys.Control) != 0 && item.Kind == NewsItemKind.News && !TickerHost.IsWeatherNotice(item))
                {
                    ItemSaveRequested?.Invoke(item); // Ctrl+click: keep it for later instead of opening it
                    return;
                }
                if (TickerHost.IsWeatherNotice(item))
                {
                    ItemOpened?.Invoke(item);
                    await WeatherWarningNavigation.OpenAsync(this, item);
                }
                else
                {
                    OpenUrl(item.Url);
                    ItemOpened?.Invoke(item);
                }
            };
            c.MouseWheel += OnCanvasMouseWheel;
            c.ContextClicked += item =>
            {
                HidePreview();
                if (item is null || string.IsNullOrWhiteSpace(item.Url))
                {
                    SettingsRequested?.Invoke();
                    return;
                }
                ShowArticleMenu(c, item);
            };
        }
        LayoutCanvases();

        scrollTimer.Tick += (_, _) => ScrollTicker();
        toastTimer.Tick += (_, _) => OnToastTimer();
        PowerChanged += ApplyPowerProfile;
        ApplyPowerProfile();
        focusTimer.Tick += (_, _) =>
        {
            CheckForeground();
            if (desktopLayer && !editMode && Visible) Native.SendToBottom(Handle);
        };
        hoverTimer.Tick += (_, _) => ShowPendingPreview();
        taskbarTimer.Tick += (_, _) => FollowTaskbarTick();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        Theme.Changed += ApplyLook;
        ApplyLook();
    }

    private void ShowArticleMenu(Control owner, NewsItem item)
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false };
        menu.Items.Add(Loc.T("menu.openArticle"), null, async (_, _) =>
        {
            if (TickerHost.IsWeatherNotice(item))
            {
                ItemOpened?.Invoke(item);
                await WeatherWarningNavigation.OpenAsync(this, item);
            }
            else
            {
                OpenUrl(item.Url);
                ItemOpened?.Invoke(item);
            }
        });
        if (item.Kind == NewsItemKind.News && !TickerHost.IsWeatherNotice(item))
        {
            menu.Items.Add(Loc.T("menu.readLater"), null, (_, _) => ItemSaveRequested?.Invoke(item));
            menu.Items.Add(Loc.T("menu.markRead"), null, (_, _) => ItemMarkReadRequested?.Invoke(item));
            if (item.Breaking && !string.IsNullOrEmpty(item.Url))
            {
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(Loc.T("menu.notBreaking"), null, (_, _) => BreakingFeedbackRequested?.Invoke(item, BreakingFeedbackKind.NotBreaking));
                menu.Items.Add(Loc.T("menu.muteSource"), null, (_, _) => BreakingFeedbackRequested?.Invoke(item, BreakingFeedbackKind.MuteSource));
                menu.Items.Add(Loc.T("menu.muteTopic"), null, (_, _) => BreakingFeedbackRequested?.Invoke(item, BreakingFeedbackKind.MuteTopic));
            }
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Loc.T("menu.copyLink"), null, (_, _) =>
        {
            try { Clipboard.SetText(item.Url); ShowToast(Loc.T("menu.linkCopied")); }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or ThreadStateException) { }
        });
        menu.Items.Add(Loc.T("menu.settings"), null, (_, _) => SettingsRequested?.Invoke());
        // Not disposed inside Closed: the menu is still handling the click that closed it (that caused "Cannot access a disposed object").
        menu.Closed += (_, _) =>
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(menu.Dispose));
        };
        menu.Show(owner, owner.PointToClient(Cursor.Position));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        appliedBackdrop = null;
        ApplyShapeRegion();   // the shape was chosen before the window existed
        base.OnHandleCreated(e);
        Native.MarkNoSnap(Handle); // DeskZones must not snap the strip while the user moves it
        ApplyLook();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        appliedBackdrop = null;
        Native.ClearNoSnap(Handle);
        base.OnHandleDestroyed(e);
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        // The user changed the Windows theme / transparency / accent colour: follow it (raised on another thread).
        if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() =>
        {
            Theme.SetMode(themeModeName, Theme.Opacity);
            ApplyLook();
        }));
    }

    /// <summary>
    /// Colour of this bar: "theme" / "taskbar" (the defaults: follow the theme, or be clear inside the taskbar),
    /// "lightblue", "accent" (the Windows accent colour, followed live) or "custom".
    /// </summary>
    public void SetBarColor(string mode, int rgb)
    {
        colorMode = mode;
        customColor = Color.FromArgb(255, Color.FromArgb(rgb));
        ApplyLook();
    }

    /// <summary>Background material preset: "acrylic" (state 4), "blur" (state 3) or "gradient" (state 2).</summary>
    public void SetBackdropStyle(string style)
    {
        backdropStyle = style;
        ApplyLook();
    }

    // Change the position, color and material as one operation; avoid intermediate DWM states.
    internal void ConfigureAppearance(TickerPosition target, string style, string mode, int rgb)
    {
        backdropStyle = style;
        colorMode = mode;
        customColor = Color.FromArgb(255, Color.FromArgb(rgb));
        SetPosition(target);
    }

    internal (string Material, string ColorMode) ConfiguredAppearance => (backdropStyle, colorMode);

    /// <summary>The tint chosen by the user for this bar, or null for the default look of the position.</summary>
    private Color? ResolveTint() => colorMode switch
    {
        "lightblue" => Color.FromArgb(176, 196, 214),
        "accent" => TaskbarStyle.AccentColor(),
        "custom" => customColor,
        _ => null
    };

    private void SetDarkTextLook()
    {
        var text = Color.FromArgb(24, 26, 30);
        var source = Color.FromArgb(0, 70, 140);
        var hover = Color.FromArgb(34, 0, 0, 0);
        canvas.SetLook(text, source, hover, text, false);
        canvasB.SetLook(text, source, hover, text, false);
    }

    private bool contrastFill;

    /// <summary>Remember which theme mode the host configured, so Windows theme changes can be followed.</summary>
    public void SetThemeModeName(string mode) => themeModeName = mode;

    /// <summary>
    /// Colours, transparency and backdrop of the strip. On the taskbar it copies the taskbar's own material
    /// (light/dark, acrylic, accent) so the two look like one surface; elsewhere it uses the Opsis/crawler theme.
    /// </summary>
    // ---- automatic text colour on transparent bars ----------------------------------------------------------------------------------------------

    private readonly ContrastChooser contrast = new();
    private readonly System.Windows.Forms.Timer sampleDebounce = new() { Interval = 500 };
    private readonly System.Windows.Forms.Timer sampleSlow = new() { Interval = 15000 };
    private bool autoText = true;
    private bool textShadow;
    private bool autoShadow;

    /// <summary>true = on a transparent bar the text is light or dark by what is behind it; false = the colour of the theme.</summary>
    public bool AutoText
    {
        get => autoText;
        set { if (autoText == value) return; autoText = value; contrast.Reset(); ApplyLook(); }
    }

    public bool TextShadow
    {
        get => textShadow;
        set { if (textShadow == value) return; textShadow = value; ApplyShadow(); }
    }

    private void ApplyShadow()
    {
        var visibleShadow = textShadow || autoShadow;
        canvas.SetTextShadow(visibleShadow);
        canvasB.SetTextShadow(visibleShadow);
    }

    /// <summary>Only a plain themed bar with a see-through background: a chosen colour, the taskbar's own text colour, the breaking red and High Contrast keep their colours.</summary>
    private bool AutoTextActive =>
        autoText && !SystemInformation.HighContrast && !breaking && position != TickerPosition.TaskbarIntegrated && !MatchDeskStrip && ResolveTint() is null
        && backdropStyle != "gradient" && (Theme.Opacity < 0.98 || backdropStyle is "blur" or "acrylic");

    private bool sampleWired;

    private void WireSampling()
    {
        if (sampleWired) return;
        sampleWired = true;
        sampleDebounce.Tick += (_, _) => { sampleDebounce.Stop(); TakeSample(); };
        // the background can also change without any event (a window moves behind the bar): a slow look every 15 s, only while the bar is shown
        sampleSlow.Tick += (_, _) => { if (Visible && AutoTextActive && !pausedByForeground) TakeSample(); };
    }

    /// <summary>The background may have changed (position, theme, wallpaper, display): measure once, after things have settled.</summary>
    private void RequestSample()
    {
        if (IsDisposed || !running || !Visible || !AutoTextActive) { sampleSlow.Stop(); sampleDebounce.Stop(); return; }
        WireSampling();
        sampleDebounce.Stop();
        sampleDebounce.Start();
        if (!sampleSlow.Enabled) sampleSlow.Start();
    }

    private void TakeSample()
    {
        if (IsDisposed || !IsHandleCreated || !Visible || !AutoTextActive) return;
        var observation = BackdropSampler.SampleDetailed(Bounds);
        if (observation is null)
        {
            // When the desktop cannot be sampled (remote/secure desktop), a shadow is safer
            // than assuming any wallpaper luminance.
            if (!autoShadow) { autoShadow = true; ApplyShadow(); }
            return;
        }
        var luminance = observation.Median;
        var dark = contrast.UseDarkText ?? ContrastChooser.Contrast(luminance, true) >= ContrastChooser.Contrast(luminance, false);
        var shadow = ContrastVariationPolicy.NeedsShadow(observation.DarkPercentile, observation.LightPercentile, dark);
        if (autoShadow != shadow) { autoShadow = shadow; ApplyShadow(); }
        var changed = contrast.Update(luminance);
        if (!changed && contrast.IsPending)
        {
            // the background looks different from what the text was chosen for: confirm after a second instead of waiting for the next slow look
            sampleDebounce.Stop();
            sampleDebounce.Interval = 1000;
            sampleDebounce.Start();
        }
        else if (sampleDebounce.Interval != 500) sampleDebounce.Interval = 500;
        if (changed)
        {
            Log.Write($"Auto text colour: background luminance {luminance:0.00} -> {(contrast.UseDarkText == true ? "dark" : "light")} text");
            ApplyAutoText(smooth: true);
        }
    }

    private void ApplyAutoText(bool smooth)
    {
        if (!AutoTextActive || contrast.UseDarkText is not { } dark) return;
        var text = dark ? Color.Black : Color.White;
        var source = dark ? Color.FromArgb(0, 70, 140) : Color.FromArgb(205, 225, 255);
        var hoverOverlay = dark ? Color.FromArgb(34, 0, 0, 0) : Color.FromArgb(48, 255, 255, 255);
        if (smooth)
        {
            canvas.SetLookSmooth(text, source, hoverOverlay, text, !dark);
            canvasB.SetLookSmooth(text, source, hoverOverlay, text, !dark);
        }
        else
        {
            canvas.SetLook(text, source, hoverOverlay, text, !dark);
            canvasB.SetLook(text, source, hoverOverlay, text, !dark);
        }
    }

    public void ApplyLook()
    {
        ApplyLookCore();
        if (IsDisposed) return;
        if (AutoTextActive && contrast.UseDarkText is not null) ApplyAutoText(smooth: false);   // the chosen colours at once: the look was just reset
        RequestSample();
    }

    private void ApplyLookCore()
    {
        if (IsDisposed) return;
        // The whole window is opaque; transparency is a property of the BACKGROUND only (DWM accent), so text and logos
        // stay crisp at any transparency setting. Black GDI pixels are where the backdrop shows through.
        Opacity = 1;
        BackColor = Color.Black;

        if (SystemInformation.HighContrast)
        {
            if (IsHandleCreated) Native.ClearBackdrop(Handle);
            appliedBackdrop = null;
            contrastFill = true;
            alertClock.Reset();
            canvas.SetAlertIntro(-1);
            var background = SystemColors.Window;
            var foreground = SystemColors.WindowText;
            BackColor = background;
            var dark = GalleryColorContrast.Foreground(background) == Color.White;
            canvas.SetFill(background);
            canvasB.SetFill(background);
            canvas.SetLook(foreground, foreground, SystemColors.Highlight, SystemColors.HighlightText, dark);
            canvasB.SetLook(foreground, foreground, SystemColors.Highlight, SystemColors.HighlightText, dark);
            return;
        }
        if (contrastFill)
        {
            contrastFill = false;
            canvas.SetFill(breaking ? BreakingRed : null);
            canvasB.SetFill(null);
        }

        if (ResolveTint() is { } tint && !breaking)
        {
            // A chosen colour: translucent background in that colour, text in whichever of dark / white reads best on it.
            var text = GalleryColorContrast.Foreground(tint);
            var light = text == Color.Black;
            var tintSource = GalleryColorContrast.Readable(light ? Color.FromArgb(0, 70, 140) : Color.FromArgb(205, 225, 255), tint);
            var hoverOverlay = light ? Color.FromArgb(34, 0, 0, 0) : Color.FromArgb(48, 255, 255, 255);
            canvas.SetLook(text, tintSource, hoverOverlay, text, !light);
            canvasB.SetLook(text, tintSource, hoverOverlay, text, !light);
            ApplyBackdrop(backdropStyle, tint, (int)Math.Round(255 * Math.Clamp(Theme.Opacity, 0.3, 1.0)));
            return;
        }

        if (position == TickerPosition.TaskbarIntegrated)
        {
            // On the taskbar: completely clear, only the text and the logos are drawn, in the taskbar's own text colour.
            var st = TaskbarStyle.Read();
            var darkSurface = !st.Light || st.AccentOnTaskbar;
            // Follow taskbar means no custom tint; the selected material still applies.
            var material = backdropStyle;
            if (material == "gradient")
            {
                // The transparent-gradient material is the light blue: dark text reads on it.
                SetDarkTextLook();
            }
            else
            {
                canvas.SetLook(st.Text, st.SourceText, st.HoverOverlay, st.Text, darkSurface);
                canvasB.SetLook(st.Text, st.SourceText, st.HoverOverlay, st.Text, darkSurface);
            }
            ApplyBackdrop(material, Color.Black, 0);
            return;
        }

        if (MatchDeskStrip)
        {
            // The bar on the desktop looks like the Opsis DeskStrip: the same dark glass (blur behind, tint 0x202228 at 40 %), white text.
            canvas.SetLook(Color.White, Color.FromArgb(150, 205, 255), Color.FromArgb(48, 255, 255, 255), Color.White, true);
            canvasB.SetLook(Color.White, Color.FromArgb(150, 205, 255), Color.FromArgb(48, 255, 255, 255), Color.White, true);
            ApplyBackdrop("blur", Color.FromArgb(0x28, 0x22, 0x20), 0x66);
            return;
        }

        var source = Theme.IsDark ? Color.FromArgb(125, 190, 255) : Color.FromArgb(0, 95, 170);
        var hover = Theme.IsDark ? Color.FromArgb(48, 255, 255, 255) : Color.FromArgb(34, 0, 0, 0);
        canvas.SetLook(Theme.Text, source, hover, Theme.Text, Theme.IsDark);
        canvasB.SetLook(Theme.Text, source, hover, Theme.Text, Theme.IsDark);
        if (backdropStyle == "gradient") SetDarkTextLook();
        if (breaking)
        {
            // Breaking news: red bar, white capital letters.
            canvas.SetLook(Color.White, Color.FromArgb(255, 220, 220), Color.FromArgb(60, 255, 255, 255), Color.White, true);
            canvas.SetFill(BreakingRed);
        }
        if (IsHandleCreated)
        {
            var baseColor = Theme.IsDark ? Color.FromArgb(0x20, 0x20, 0x20) : Color.FromArgb(0xF3, 0xF3, 0xF3);
            // Dark text needs a light surface behind it: the light theme never gets more transparent than ~75 %.
            var (glass, glassAlpha) = Native.GlassTint(baseColor, Theme.Accent, Theme.Opacity, Theme.IsDark ? 18 : 0xC0);
            ApplyBackdrop(backdropStyle, glass, glassAlpha);
        }
    }

    // The ticker must never steal focus from the application the user is working in,
    // and it should not appear in Alt+Tab.
    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            Theme.Changed -= ApplyLook;
            if (appBarRegistered && IsHandleCreated) Native.AppBarRemove(Handle);
            appBarRegistered = false;
            PowerChanged -= ApplyPowerProfile;
            taskbarTimer.Dispose();
            scrollTimer.Dispose();
            toastTimer.Dispose();
            sampleDebounce.Dispose();
            sampleSlow.Dispose();
            focusTimer.Dispose();
            hoverTimer.Dispose();
            preview?.Dispose();
            canvas.Dispose();
            canvasB.Dispose();
        }
        base.Dispose(disposing);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        // Raised on a different thread.
        if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(Reposition));
    }

    /// <summary>
    /// Rebuilds the strip (the left half when split). A normal refresh keeps what the reader sees where it is (the entry at the left edge is found
    /// again, see <see cref="ScrollAnchor"/>); a different <paramref name="savedOffset"/> than the one shown now is an explicit request and is applied.
    /// With <paramref name="keepPlace"/> false the pixel position is simply restored (urgent headlines taking over the bar).
    /// </summary>
    public void SetItems(IEnumerable<NewsItem> items, double savedOffset, bool keepPlace = true)
    {
        HidePreview();
        Rebuild(canvas, items, savedOffset, keepPlace);
        // A strip that does not scroll (a placeholder while loading) must not erase the remembered position.
        if (canvas.IsScrollable()) state.RestoreScroll(new TickerScrollState(canvas.GetOffset()));
    }

    /// <summary>Rebuilds the right half of a split bar.</summary>
    public void SetItemsB(IEnumerable<NewsItem> items, double savedOffset, bool keepPlace = true)
    {
        HidePreview();
        Rebuild(canvasB, items, savedOffset, keepPlace);
        if (canvasB.IsScrollable()) state.SetScrollOffsetB(canvasB.GetOffset());
    }

    private void Rebuild(TickerCanvas target, IEnumerable<NewsItem> items, double savedOffset, bool keepPlace)
    {
        var before = target.CapturePlace();
        target.SetItems(items.ToList());
        target.SetShowIcons(showIcons);
        // "The same position as shown" means an ordinary refresh; anything else was asked for (a new category starts at 0, a restored bar).
        var refresh = keepPlace && before.Entries.Count > 0 && before.Loop > 0 && Math.Abs(savedOffset - before.Offset) < 2.0;
        var after = target.CapturePlace();
        target.SetOffset(refresh ? ScrollAnchor.Relocate(before.Entries, before.Loop, before.Offset, after.Entries, after.Loop) : savedOffset);
    }

    /// <summary>Splits the bar in the middle: two independent strips side by side.</summary>
    public void SetSplit(bool value)
    {
        if (split == value) return;
        split = value;
        canvasB.Visible = value;
        canvas.SetDivider(value);
        LayoutCanvases();
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsSplit => split;

    private void LayoutCanvases()
    {
        if (split)
        {
            var half = ClientSize.Width / 2;
            canvas.SetBounds(0, 0, half, ClientSize.Height);
            canvasB.SetBounds(half, 0, ClientSize.Width - half, ClientSize.Height);
        }
        else
        {
            canvas.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
        }
    }

    private static void OpenUrl(string? url)
    {
        if (!NetGuard.IsPublicHttpUrl(url)) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return;
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            Debug.WriteLine($"Opsis News Crawler: cannot open link: {ex.Message}");
        }
    }

    // ---- hover preview -------------------------------------------------------------------

    private void OnHoverChanged(NewsItem? item, Rectangle screenRect)
    {
        hoverTimer.Stop();
        if (item is null || !ShowPreview || string.IsNullOrEmpty(item.Url) || item.Kind != NewsItemKind.News)
        {
            HidePreview();
            return;
        }

        // Wait a moment so that moving the mouse across the strip does not flash cards.
        pendingHoverItem = item;
        pendingHoverRect = screenRect;
        hoverTimer.Start();
    }

    private void ShowPendingPreview()
    {
        hoverTimer.Stop();
        if (pendingHoverItem is null || !ShowPreview || !(canvas.IsMouseInside() || canvasB.IsMouseInside()) || pausedByForeground) return;

        preview ??= new ArticlePreviewForm();
        preview.ShowFor(pendingHoverItem, pendingHoverRect, preferAbove: position != TickerPosition.Top);
    }

    private void HidePreview()
    {
        hoverTimer.Stop();
        pendingHoverItem = null;
        preview?.HidePreview();
    }

    private void OnCanvasMouseWheel(object? sender, MouseEventArgs e)
    {
        if (sender is not TickerCanvas target || !running || editMode || !Visible ||
            !(ReferenceEquals(target, canvas) || (split && ReferenceEquals(target, canvasB))) ||
            !target.IsMouseInside() || !target.ClientRectangle.Contains(e.Location) || e.Delta == 0) return;
        // Over the second half of a split bar only that half changes; everywhere else the first half (or the whole bar) does.
        if (split && ReferenceEquals(sender, canvasB))
        {
            var current = scrollSpeedB > 0 ? scrollSpeedB : scrollSpeed;
            var next = TickerSpeedInput.WheelSpeed(current, e.Delta, true, SpeedWheelStep);
            if (next == current) return;
            ScrollSpeedB = next;
            ScrollSpeedBChanged?.Invoke(scrollSpeedB);
            return;
        }
        var nextSpeed = TickerSpeedInput.WheelSpeed(scrollSpeed, e.Delta, true, SpeedWheelStep);
        if (nextSpeed == scrollSpeed) return;
        ScrollSpeed = nextSpeed;
        ScrollSpeedChanged?.Invoke(scrollSpeed);
    }

    // ---- scrolling -----------------------------------------------------------------------

    private void ScrollTicker()
    {
        // Time based, so the speed does not depend on how precisely the timer fires.
        var dt = stepper.Step(clock.Elapsed.TotalSeconds);

        if (alertClock.IsRunning)
        {
            var t = alertClock.Elapsed.TotalSeconds;
            canvas.SetAlertIntro(t);
            if (t >= 3.9) alertClock.Stop();
        }
        canvas.TickAnimation();

        if (!Visible || hiddenByFullscreen || hiddenByTaskbar || pausedByForeground || manuallyPaused) return;
        if (PauseOnHover && (canvas.IsMouseInside() || (split && canvasB.IsMouseInside()))) return;

        Advance(canvas, dt, scrollSpeed, () => state.ScrollOffset, state.SetScrollOffset);
        if (split) Advance(canvasB, dt, scrollSpeedB > 0 ? scrollSpeedB : scrollSpeed, () => state.ScrollOffsetB, state.SetScrollOffsetB);
    }

    private void Advance(TickerCanvas c, double dt, double speed, Func<double> getOffset, Action<double> setOffset)
    {
        if (!c.IsScrollable())
        {
            c.SetOffset(0);   // nothing to scroll; the remembered position stays for when there is again
            return;
        }

        var next = ScrollStepper.AdvanceOffset(getOffset(), speed * dt, c.GetLoopLength());
        setOffset(next);
        c.SetOffset(next);

        c.RefreshHoverFromCursor();
    }

    private void SyncPauseState()
    {
        stepper.Restart(clock.Elapsed.TotalSeconds);
        if (pausedByForeground || manuallyPaused) state.Pause();
        else state.Resume();
    }

    private void CheckForeground()
    {
        if (!running) return;

        // Never draw over a fullscreen video / browser / game: hide, and come back afterwards.
        var integrated = position == TickerPosition.TaskbarIntegrated;
        var monitor = (Screen.PrimaryScreen ?? Screen.AllScreens[0]).Bounds;
        var candidate = Native.IsFullscreenAppActive(Handle, hostWindowDetector, integrated ? monitor : null);
        var fullscreen = integrated ? TaskbarMaintenance.ConfirmFullscreen(candidate, fullscreenObserved, hiddenByFullscreen) : candidate;
        fullscreenObserved = candidate;
        hiddenByFullscreen = fullscreen;
        if (fullscreen)
        {
            slideActive = false;
            if (Visible) { HidePreview(); Hide(); }
        }
        else if (!integrated && !Visible && !hiddenByTaskbar)
        {
            Reposition();
            Show();
        }
        // Integrated visibility is owned exclusively by FollowTaskbarTick, which
        // also knows the current Explorer/auto-hide state. No competing Show calls.
        if (fullscreen) return;

        if (!PauseOnForeground)
        {
            if (pausedByForeground)
            {
                pausedByForeground = false;
                SyncPauseState();
            }
            return;
        }

        var desktop = Native.IsDesktopForeground(Handle, hostWindowDetector);
        if (!desktop && !pausedByForeground)
        {
            // Another program took over: freeze exactly where we are (the offset stays in the state).
            pausedByForeground = true;
            SyncPauseState();
            HidePreview();
        }
        else if (desktop && pausedByForeground)
        {
            // Back on the desktop: refresh the news (which keeps the position) and continue.
            pausedByForeground = false;
            SyncPauseState();
            RefreshRequested?.Invoke();
        }
    }

    // ---- placement -----------------------------------------------------------------------

    public void SetPosition(TickerPosition value)
    {
        var notifyHiddenReset = false;
        if (position != value)
        {
            slideActive = false;
            animToY = int.MinValue;
            fullscreenObserved = false;
            hiddenByFullscreen = false;
            notifyHiddenReset = hiddenByTaskbar;
            hiddenByTaskbar = false;
            observedTaskbar = IntPtr.Zero;
            measuredSpan = null;
            spanMeasured = false;
            integratedFallback = false;
            measurementGeneration++;
        }
        position = value;
        if (notifyHiddenReset) HiddenByTaskbarChanged?.Invoke();
        if (value != TickerPosition.Custom) SetEditMode(false);
        ApplyLook();
        Reposition();
    }

    /// <summary>Position used by <see cref="TickerPosition.Custom"/> (screen coordinates; the height is fixed).</summary>
    public void SetCustomBounds(Rectangle bounds)
    {
        customBounds = bounds;
        if (position == TickerPosition.Custom) Reposition();
    }

    /// <summary>Lets the user drag the strip with the mouse (move) and by its ends (width). Only in Custom position.</summary>
    public void SetEditMode(bool on)
    {
        editMode = on && position == TickerPosition.Custom;
        canvas.SetPassThrough(editMode);
        canvasB.SetPassThrough(editMode);
        if (editMode)
        {
            MinimumSize = new Size(200, TickerHeight);
            MaximumSize = new Size(0, TickerHeight);
        }
        else
        {
            MinimumSize = Size.Empty;
            MaximumSize = Size.Empty;
        }
        if (desktopLayer && IsHandleCreated)
        {
            // A bar that lies on the desktop must come to the front while it is moved, otherwise other windows hide it.
            if (editMode) Native.KeepTopMost(Handle); else Native.SendToBottom(Handle);
        }
        if (editMode) SnapCursorToBar();
    }

    /// <summary>
    /// When moving starts, the mouse pointer jumps onto the middle of the bar and shows the four-arrow move cursor,
    /// so the user can drag the bar at once (the settings button that started the move is somewhere else on the screen).
    /// </summary>
    private void SnapCursorToBar()
    {
        try
        {
            var b = Bounds;
            Cursor.Position = new Point(b.Left + b.Width / 2, b.Top + b.Height / 2);
            Cursor.Current = Cursors.SizeAll;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Not allowed to move the pointer (e.g. a secure desktop): the bar can still be dragged.
        }
    }

    /// <summary>A bar for another monitor: sits at the bottom of that screen's work area, nothing else of the primary taskbar logic applies.</summary>
    public Screen? TargetScreen { get; set; }

    private Rectangle BottomStrip(Screen screen, int h)
    {
        if (TargetScreen is not null) return TaskbarPlacement.GetBottomWorkArea(screen, h);
        var b = screen.Bounds;
        if (!FollowTaskbar) return TaskbarPlacement.GetScreenBottom(screen, h);
        if (Native.IsTaskbarAutoHide())
        {
            // The work area ignores an auto-hide taskbar; follow its visible part instead.
            var visible = Native.GetVisibleBottomTaskbarHeight(b);
            return new Rectangle(b.Left, b.Bottom - visible - h - AutoHideGap(visible), b.Width, h);
        }
        return TaskbarPlacement.GetBottomWorkArea(screen, h);
    }

    public void Reposition()
    {
        if (position == TickerPosition.TaskbarIntegrated && slideActive) return;
        var screen = TargetScreen ?? Screen.PrimaryScreen ?? Screen.AllScreens[0];
        var wa = screen.WorkingArea;
        var h = TickerHeight;
        var wantAppBar = running && ReserveSpace && position is TickerPosition.Top or TickerPosition.BottomTaskbar;

        if (!wantAppBar && appBarRegistered)
        {
            Native.AppBarRemove(Handle);
            appBarRegistered = false;
        }

        Rectangle target;
        switch (position)
        {
            case TickerPosition.Top:
                if (wantAppBar)
                {
                    if (!appBarRegistered) appBarRegistered = Native.AppBarRegister(Handle);
                    target = Native.AppBarSetPos(Handle, screen.Bounds, Native.ABE_TOP, h);
                }
                else target = new Rectangle(wa.Left, wa.Top, wa.Width, h);
                break;
            case TickerPosition.Center:
                var w = Math.Min(1000, wa.Width);
                target = new Rectangle(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2, w, h);
                break;
            case TickerPosition.Custom:
                target = customBounds.Width >= 200 && Screen.AllScreens.Any(s => s.Bounds.IntersectsWith(customBounds))
                    ? new Rectangle(customBounds.Left, customBounds.Top, customBounds.Width, h)
                    : BottomStrip(screen, h);
                break;
            case TickerPosition.TaskbarIntegrated:
                var tb = Native.GetTaskbarRect();
                if (tb.IsEmpty)
                {
                    if (running) return; // transient Explorer restart
                    target = BottomStrip(screen, h);
                    break;
                }
                integratedFallback = tb.Width < tb.Height || (TaskbarAutoDetect && spanMeasured &&
                    (measuredSpan is not { } valid || Math.Min(tb.Right, valid.Right) - Math.Max(tb.Left, valid.Left) < TaskbarMaintenance.MinimumIntegratedWidth));
                if (integratedFallback)
                {
                    // No safe horizontal gap: keep the ticker available above the
                    // taskbar, rather than covering pinned apps or disappearing.
                    target = BottomStrip(screen, h);
                    break;
                }
                var left = tb.Left + Math.Max(0, TaskbarLeftOffset);
                var right = tb.Right - Math.Max(0, TaskbarRightOffset);
                if (TaskbarAutoDetect && measuredSpan is { } span)
                {
                    left = Math.Max(tb.Left, span.Left);
                    right = Math.Min(tb.Right, span.Right);
                }
                else
                {
                    // Manual offsets retain their existing minimum; measured spans never grow into buttons.
                    left = Math.Clamp(left, tb.Left, Math.Max(tb.Left, tb.Right - Math.Min(200, tb.Width)));
                    right = Math.Clamp(right, left + Math.Min(200, tb.Width), tb.Right);
                }
                target = new Rectangle(left, tb.Top, right - left, tb.Height);
                if (target != lastLoggedIntegrated)
                {
                    // Help to find out why a bar inside the taskbar might not match its height on another PC.
                    lastLoggedIntegrated = target;
                    var (tbDpi, ownDpi) = IsHandleCreated ? Native.DescribeDpi(Handle) : (0u, 0u);
                    Log.Write($"Bar inside the taskbar: taskbar {tb.Left},{tb.Top} {tb.Width}x{tb.Height} (dpi {tbDpi}), bar {target.Left},{target.Top} {target.Width}x{target.Height} (window dpi {ownDpi}, screen {screen.Bounds.Width}x{screen.Bounds.Height})");
                }
                break;
            default:
                if (wantAppBar)
                {
                    if (!appBarRegistered) appBarRegistered = Native.AppBarRegister(Handle);
                    target = Native.AppBarSetPos(Handle, screen.Bounds, Native.ABE_BOTTOM, h);
                    // With an auto-hide taskbar the reserved strip is at the very bottom; lift it together with the taskbar.
                    if (FollowTaskbar && Native.IsTaskbarAutoHide()) target = BottomStrip(screen, h);
                }
                else target = BottomStrip(screen, h);
                break;
        }

        // A rounded or pill bar that spans the whole screen would show its curves outside the screen: it floats with a margin instead.
        if (ShapeInset > 0 && (position is TickerPosition.Top or TickerPosition.BottomTaskbar || TargetScreen is not null) && target.Width > 2 * ShapeInset + 200)
            target = new Rectangle(target.Left + ShapeInset, target.Top, target.Width - 2 * ShapeInset, target.Height);

        if (Bounds != target) Bounds = target;
    }

    /// <summary>Horizontal margin of a full-width bar that has a rounded or pill shape (0 for the plain rectangle).</summary>
    private int ShapeInset => shape == "rect" ? 0 : 28;

    private string lastTaskbarStyle = "";

    private void FollowTaskbarTick()
    {
        if (!running || editMode || TargetScreen is not null) return;
        taskbarTick++;
        if (taskbarTick % 30 == 1) autoHide = Native.IsTaskbarAutoHide();

        if (position == TickerPosition.TaskbarIntegrated)
        {
            // A bar inside the taskbar hides and shows together with it - and slides out and in like the taskbar does,
            // not a jump (the bar above the taskbar already does the same).
            var taskbar = Native.GetTaskbarHandle();
            if (taskbar == IntPtr.Zero)
            {
                slideActive = false;
                if (Visible) { HidePreview(); Hide(); }
                observedTaskbar = IntPtr.Zero;
                return;
            }
            if (taskbar != observedTaskbar)
            {
                observedTaskbar = taskbar;
                measuredSpan = null;
                spanMeasured = false;
                slideActive = false;
                measurementGeneration++;
                autoHide = Native.IsTaskbarAutoHide();
                lastTaskbarStyle = "";
                appliedBackdrop = null;
            }
            CompleteTaskbarMeasurement();
            var cloaked = !integratedFallback && autoHide && Native.IsTaskbarHiddenByAutoHide();
            if (cloaked != hiddenByTaskbar)
            {
                hiddenByTaskbar = cloaked;
                HiddenByTaskbarChanged?.Invoke();
                var screenBottom = (Screen.PrimaryScreen ?? Screen.AllScreens[0]).Bounds.Bottom;
                if (cloaked)
                {
                    if (Visible)
                    {
                        HidePreview();
                        StartSlide(Top, screenBottom);
                    }
                }
                else if (!hiddenByFullscreen && integratedFallback)
                {
                    slideActive = false;
                    Reposition();
                    if (!Visible) Show();
                }
                else if (!hiddenByFullscreen)
                {
                    if (!Visible)
                    {
                        Reposition();
                        Top = screenBottom;
                        Show();
                    }
                    var tbTop = Native.GetTaskbarRect();
                    StartSlide(Top, tbTop.IsEmpty ? Top : tbTop.Top);
                }
            }
            if (hiddenByFullscreen)
            {
                slideActive = false;
                if (Visible) Hide();
                return;
            }
            if (slideActive)
            {
                StepSlide();
                return;
            }
            if (hiddenByTaskbar)
            {
                if (Visible) Hide();
                return;
            }
            if (!Visible)
            {
                if (hiddenByFullscreen) return;
                Reposition();
                Show();
            }
            // The taskbar can take the top of the z-order and its size / icons change: look again about every second, but touch the window only when something is really wrong
            // (see TaskbarMaintenance: re-setting the z-order and the backdrop every second made the bar flicker, and it fought with the tray overflow window).
            var style = taskbarTick % TaskbarMaintenance.CheckEvery == 0 ? TaskbarStyle.Read().ToString() : lastTaskbarStyle;
            var flyout = Native.IsShellFlyoutActive();
            var todo = TaskbarMaintenance.Decide(taskbarTick, style != lastTaskbarStyle, flyout, taskbarTick % TaskbarMaintenance.TopCheckEvery != 0 || !Native.IsTaskbarCovering(Handle));
            if (todo.KeepOnTop && !integratedFallback) Native.RestoreAboveTaskbar(Handle);
            if (todo.ApplyLook)
            {
                // Rare recovery is deliberate; normal refreshes never reapply identical composition.
                if (taskbarTick % TaskbarMaintenance.LookRefreshEvery == 0) appliedBackdrop = null;
                ApplyLook(); lastTaskbarStyle = style;
            }
            if (todo.Reposition) Reposition();
            if (!flyout && TaskbarAutoDetect && measurementTask is null && (taskbarTick % 66 == 2 || !spanMeasured && taskbarTick % 10 == 2))
                MeasureTaskbarInBackground();
            return;
        }

        if (!Visible) return;
        if (position != TickerPosition.BottomTaskbar || !FollowTaskbar) return;
        if (!autoHide)
        {
            animToY = int.MinValue;
            return;
        }

        // The bar rides on top of the taskbar: when the taskbar slides out of the way the bar goes down to the screen edge,
        // when it comes back the bar goes up again - with the same short ease-out, not a jump.
        var screen = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        var b = screen.Bounds;
        var visibleHeight = Native.GetVisibleBottomTaskbarHeight(b);
        var targetY = b.Bottom - visibleHeight - TickerHeight - AutoHideGap(visibleHeight);
        var inset = ShapeInset;
        if (Left != b.Left + inset || Width != b.Width - 2 * inset || Height != TickerHeight)
            Bounds = new Rectangle(b.Left + inset, Top, b.Width - 2 * inset, TickerHeight);

        if (animToY != targetY)
        {
            animFromY = Top;
            animToY = targetY;
            animStartMs = clock.ElapsedMilliseconds;
        }
        if (Top != animToY)
        {
            var t = Math.Min(1.0, (clock.ElapsedMilliseconds - animStartMs) / 170.0);
            var eased = 1 - Math.Pow(1 - t, 3);
            Top = animFromY + (int)Math.Round((animToY - animFromY) * eased);
        }
    }

    /// <summary>
    /// While an auto-hide taskbar is hidden the bar must not cover the last pixel rows of the screen: the pointer has to reach
    /// the edge for the taskbar to come back.
    /// </summary>
    private static int AutoHideGap(int visibleTaskbarHeight) => visibleTaskbarHeight == 0 ? 2 : 0;

    private bool slideActive;
    private long slideStartMs;
    private int slideFrom, slideTo;

    private void StartSlide(int from, int to)
    {
        slideFrom = from;
        slideTo = to;
        slideStartMs = clock.ElapsedMilliseconds;
        slideActive = from != to;
    }

    /// <summary>One step of the slide of a bar inside an auto-hiding taskbar (170 ms, ease-out).</summary>
    private void StepSlide()
    {
        var t = Math.Min(1.0, (clock.ElapsedMilliseconds - slideStartMs) / 170.0);
        var eased = 1 - Math.Pow(1 - t, 3);
        Top = slideFrom + (int)Math.Round((slideTo - slideFrom) * eased);
        if (t < 1.0) return;
        slideActive = false;
        if (hiddenByTaskbar) Hide();
        else Reposition();
    }

    private void SetHiddenByTaskbar(bool hidden)
    {
        if (hidden == hiddenByTaskbar) return;
        hiddenByTaskbar = hidden;
        HiddenByTaskbarChanged?.Invoke();
        if (hidden)
        {
            if (Visible)
            {
                HidePreview();
                Hide();
            }
        }
        else if (!Visible && !hiddenByFullscreen)
        {
            Show();
            Reposition();
        }
    }

    private void MeasureTaskbarInBackground()
    {
        measurementTaskGeneration = measurementGeneration;
        measurementTask = Task.Run(() =>
        {
            try { return TaskbarMetrics.MeasureFreeSpan(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return default; }
        });
    }

    // Poll the single worker from the existing UI timer. No BeginInvoke callback
    // can be lost when Explorer or this form recreates its window handle.
    private void CompleteTaskbarMeasurement()
    {
        if (measurementTask is not { IsCompleted: true } completed) return;
        measurementTask = null;
        if (!completed.IsCompletedSuccessfully) { _ = completed.Exception; return; }
        if (measurementTaskGeneration != measurementGeneration || !TaskbarAutoDetect) return;
        var measurement = completed.Result;
        if (!measurement.Known) return;
        if (spanMeasured && measuredSpan == measurement.Span) return;
        spanMeasured = true;
        measuredSpan = measurement.Span;
        if (!slideActive && !hiddenByTaskbar && !hiddenByFullscreen && !Native.IsShellFlyoutActive()) Reposition();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!IsDisposed && running) { stepper.Restart(clock.Elapsed.TotalSeconds); RequestSample(); }
    }

    private const int WM_NCHITTEST = 0x84, WM_EXITSIZEMOVE = 0x232, WM_SETCURSOR = 0x20;

    protected override void WndProc(ref Message m)
    {
        // While the bar is being moved, the whole bar (except the two width handles) shows the four-arrow move cursor.
        if (editMode && m.Msg == WM_SETCURSOR && (int)(m.LParam.ToInt64() & 0xFFFF) == 2) // HTCAPTION
        {
            Cursor.Current = Cursors.SizeAll;
            m.Result = new IntPtr(1);
            return;
        }
        if (editMode && m.Msg == WM_NCHITTEST)
        {
            var lp = m.LParam.ToInt64();
            var pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            m.Result = new IntPtr(pt.X < 10 ? 10 : pt.X >= Width - 10 ? 11 : 2); // HTLEFT / HTRIGHT / HTCAPTION
            return;
        }
        if (m.Msg == WM_EXITSIZEMOVE && editMode)
            PlacementEdited?.Invoke(Bounds);
        if (appBarRegistered && m.Msg == Native.AppBarCallbackMessage && m.WParam.ToInt32() == Native.ABN_POSCHANGED)
            BeginInvoke(new Action(Reposition));
        base.WndProc(ref m);
    }

    /// <summary>
    /// Breaking news: the bar turns red, text goes to capitals and the intro plays (the app icon grows from the middle,
    /// then "BREAKING NEWS" fades in and out). Only meaningful on the main bar.
    /// </summary>
    public void StartBreaking()
    {
        breaking = true;
        canvas.SetUppercase(true);
        ApplyLook();
        if (!SystemInformation.HighContrast)
        {
            canvas.SetAlertIntro(0);
            alertClock.Restart();
        }
    }

    public void EndBreaking()
    {
        breaking = false;
        alertClock.Reset();
        canvas.SetAlertIntro(-1);
        canvas.SetUppercase(false);
        canvas.SetFill(null);
        canvas.SetLiveButton(false);
        ApplyLook();
    }

    /// <summary>Shows the pulsing live button (only while breaking news is active).</summary>
    public void SetLiveAvailable(bool available) => canvas.SetLiveButton(available && breaking);

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsBreaking => breaking;

    public void RequestRefresh() => RefreshRequested?.Invoke();

    public void StartTicker()
    {
        if (running) return;
        running = true;
        autoHide = Native.IsTaskbarAutoHide();
        var integrated = position == TickerPosition.TaskbarIntegrated;
        Reposition();
        var hidden = integrated && !integratedFallback && autoHide && Native.IsTaskbarHiddenByAutoHide();
        if (hiddenByTaskbar != hidden) { hiddenByTaskbar = hidden; HiddenByTaskbarChanged?.Invoke(); }
        if (!hidden && (!integrated || Native.GetTaskbarHandle() != IntPtr.Zero)) Show();
        RequestSample();
        taskbarTimer.Start();
        stepper.Restart(clock.Elapsed.TotalSeconds);
        focusTimer.Start();
        scrollTimer.Start();
    }

    public void StopTicker()
    {
        running = false;
        measurementGeneration++;
        slideActive = false;
        fullscreenObserved = false;
        hiddenByFullscreen = false;
        if (hiddenByTaskbar) { hiddenByTaskbar = false; HiddenByTaskbarChanged?.Invoke(); }
        animToY = int.MinValue;
        taskbarTimer.Stop();
        sampleDebounce.Stop();
        sampleSlow.Stop();
        if (appBarRegistered)
        {
            Native.AppBarRemove(Handle);
            appBarRegistered = false;
        }
        HidePreview();
        scrollTimer.Stop();
        focusTimer.Stop();
        toastTimer.Stop();
        Hide();
    }

    public void PauseTicker()
    {
        manuallyPaused = true;
        SyncPauseState();
    }

    public void ResumeTicker()
    {
        manuallyPaused = false;
        SyncPauseState();
    }
}
