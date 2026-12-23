using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using OpsisNewsCrawler.Core;
using System.Drawing.Drawing2D;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// Preview of a live video source (a YouTube live stream or a web TV page) in a rectangular window above the bar.
/// It is opened by the user from the pulsing "live" button (never automatically) and has play/pause, maximize/restore and close.
/// </summary>
internal sealed class LivePreviewForm : Form
{
    private const int Skew = 0; // a plain rectangle
    private const int ToolbarHeight = 72;

    private readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
    private readonly Panel toolbar = new() { Dock = DockStyle.Bottom, Height = ToolbarHeight };
    private readonly FlatButton playPause = new();
    private readonly FlatButton maximize = new();
    private readonly FlatButton close = new();
    private readonly FlatButton retry = new();
    private readonly ToolTip actionTips = new();
    private readonly Label title = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly Label message = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Visible = false };
    private string url;
    private string name;
    private readonly IReadOnlyList<LiveVideoChoice> channels;
    private readonly ComboBox channelPicker = new()
    {
        Width = 180, DropDownStyle = ComboBoxStyle.DropDownList,
        FlatStyle = FlatStyle.Flat, AccessibleName = "Live stream channel"
    };
    private Rectangle normalBounds;
    private bool maximized;
    private bool playing = true;
    private bool navigationReady, toggling, released;
    private long channelGeneration;
    private ulong? activeNavigationId;
    private readonly Font bodyFont = new("Segoe UI", 9.5f);
    private readonly Font actionFont = new("Segoe UI Symbol", 11f);

    public LivePreviewForm(string name, string url, Rectangle anchorBar)
        : this(new[] { new LiveVideoChoice(name, url, 0, "", Array.Empty<string>()) }, anchorBar) { }

    public LivePreviewForm(IReadOnlyList<LiveVideoChoice> channels, Rectangle anchorBar)
    {
        if (channels.Count == 0) throw new ArgumentException("No configured live streams", nameof(channels));
        this.channels = channels;
        name = channels[0].Name;
        url = channels[0].Url;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Text = Loc.T("app.name") + " — " + name;
        Icon = AppIcon.Get();
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = bodyFont;
        KeyPreview = true;

        // Screen-aware 16:9 popup: stays on the selected monitor at 100/150/200% DPI.
        var screen = Screen.FromRectangle(anchorBar).WorkingArea;
        normalBounds = UiDpiLayout.PopupAt(anchorBar, screen, DeviceDpi, toolbarPx: ToolbarHeight);
        Bounds = normalBounds;

        playPause.Text = "⏸";
        playPause.Enabled = false;
        maximize.Text = "⤢";
        close.Text = "✕";
        retry.Text = "↻";
        retry.Visible = false;
        retry.AccessibleName = Loc.T("tray.refresh");
        actionTips.SetToolTip(retry,retry.AccessibleName);
        foreach (var b in new[] { playPause, maximize, close, retry })
        {
            b.Padding = new Padding(10, 3, 10, 3);
            b.Font = actionFont;
            b.Margin = new Padding(0, 6, 6, 6);
        }
        playPause.Click += async (_, _) => await TogglePlayAsync();
        maximize.Click += (_, _) => ToggleMaximize();
        close.Click += (_, _) => Close();
        retry.Click += (_, _) => NavigateCurrent();

        title.Text = name;
        title.ForeColor = Theme.TextMuted;
        channelPicker.Items.AddRange(channels.Select(c => (object)c.Name).ToArray());
        channelPicker.SelectedIndex = 0;
        channelPicker.SelectedIndexChanged += (_, _) => SwitchChannel(channelPicker.SelectedIndex);
        channelPicker.Visible = channels.Count > 1;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(8, 0, 8, 0) };
        buttons.AutoScroll = true; // never hide close/retry on a narrow or high-DPI popup
        buttons.Controls.AddRange(new Control[] { channelPicker, playPause, maximize, retry, close });
        toolbar.Controls.Add(buttons);
        title.Dock = DockStyle.Top;
        title.Height = 28;
        title.AccessibleName = name;
        title.UseMnemonic = false;
        close.AccessibleName = Loc.T("btn.close");
        actionTips.SetToolTip(close, close.AccessibleName);
        channelPicker.AccessibleName = Loc.T("live.channel");
        actionTips.SetToolTip(channelPicker, channelPicker.AccessibleName);
        RefreshToolbarLabels();
        channelPicker.BackColor = Theme.Surface;
        channelPicker.ForeColor = Theme.Text;
        void FitToolbar()
        {
            var scale = DeviceDpi / 96f;
            title.Height = (int)Math.Round(28 * scale);
            toolbar.Height = title.Height + (int)Math.Round(44 * scale);
            var actionWidth = new[] { playPause, maximize, close, retry }.Where(b=>b!=retry||retry.Visible)
                .Sum(b => b.GetPreferredSize(Size.Empty).Width + b.Margin.Horizontal);
            channelPicker.Width = Math.Clamp(buttons.ClientSize.Width - buttons.Padding.Horizontal - actionWidth - channelPicker.Margin.Horizontal, 60, (int)Math.Round(220 * scale));
        }
        buttons.SizeChanged += (_, _) => FitToolbar();
        retry.VisibleChanged += (_, _) => FitToolbar();
        DpiChanged += (_, _) => FitToolbar();
        title.Padding = new Padding(14, 0, 0, 0);
        toolbar.Controls.Add(title);
        FitToolbar();
        toolbar.BackColor = Theme.Surface;
        buttons.BackColor = Theme.Surface;
        title.BackColor = Theme.Surface;

        message.ForeColor = Theme.TextMuted;
        Controls.Add(message);
        Controls.Add(web);
        Controls.Add(toolbar);
        // WinForms docks from back to front: reserve the bottom band before either fill surface.
        toolbar.SendToBack();
        web.BringToFront();
        Theme.Changed += ApplyLook;
        ApplyLook();

        Resize += (_, _) => ApplyShape();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                if (maximized) ToggleMaximize();
                else Close();
            }
        };
        Load += async (_, _) => await StartAsync();
        ApplyShape();
    }

    private void ApplyLook()
    {
        if (released || IsDisposed || Disposing) return;
        var high = SystemInformation.HighContrast;
        BackColor = high ? SystemColors.Window : Theme.Background;
        ForeColor = high ? SystemColors.WindowText : Theme.Text;
        toolbar.BackColor = title.BackColor = channelPicker.BackColor = high ? SystemColors.Window : Theme.Surface;
        title.ForeColor = channelPicker.ForeColor = message.ForeColor = ForeColor;
        foreach (Control child in toolbar.Controls)
            if (child is FlowLayoutPanel flow) flow.BackColor = toolbar.BackColor;
        foreach (var b in new[] { playPause, maximize, close, retry }) { b.BackColor = toolbar.BackColor; b.ForeColor = ForeColor; b.Invalidate(); }
        Invalidate();
    }

    /// <summary>The rectangle (or the whole screen when maximized).</summary>
    private void ApplyShape()
    {
        if (maximized)
        {
            Region = null;
            return;
        }
        Region = null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (maximized) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Theme.Accent, 3f);
        e.Graphics.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
    }

    internal static bool AllowsLiveNavigation(string? address) =>
        NetGuard.IsPublicHttpUrl(address) || string.Equals(address, "about:blank", StringComparison.OrdinalIgnoreCase);

    internal static bool AllowsLiveResource(string? address)
    {
        if (AllowsLiveNavigation(address)) return true;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme == "data") return true; // inline images/media
        if (uri.Scheme == "blob") return NetGuard.IsPublicHttpUrl(address![5..]);
        return uri.Scheme is "ws" or "wss" && string.IsNullOrEmpty(uri.UserInfo) && NetGuard.IsPublicHost(uri.IdnHost);
    }

    private async Task StartAsync()
    {
        try
        {
            var folder = Path.Combine(CrawlerDataPaths.LocalRoot, "webview2");
            var env = await CoreWebView2Environment.CreateAsync(null, folder);
            if (IsDisposed || Disposing) return;
            await web.EnsureCoreWebView2Async(env);
            if (IsDisposed || Disposing) return;
            var settings = web.CoreWebView2.Settings;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            web.CoreWebView2.NewWindowRequested += (_, e) => e.Handled = true; // links stay in the preview
            // A web page of the user's choice runs here: no camera/microphone/location, no downloads, only http(s).
            web.CoreWebView2.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            web.CoreWebView2.DownloadStarting += (_, e) => e.Cancel = true;
            web.CoreWebView2.NavigationStarting += (_, e) =>
            {
                if (!AllowsLiveNavigation(e.Uri)) { e.Cancel = true; return; }
                channelGeneration++;
                activeNavigationId = e.NavigationId;
                navigationReady = false;
                RefreshToolbarLabels();
            };
            web.CoreWebView2.FrameNavigationStarting += (_, e) => { if (!AllowsLiveNavigation(e.Uri)) e.Cancel = true; };
            web.CoreWebView2.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
                CoreWebView2WebResourceRequestSourceKinds.All);
            web.CoreWebView2.WebResourceRequested += (_, e) =>
            {
                if (!AllowsLiveResource(e.Request.Uri))
                    e.Response = env.CreateWebResourceResponse(new MemoryStream(), 403, "Forbidden", "Content-Type: text/plain");
            };
            web.CoreWebView2.NavigationCompleted += (_, e) =>
            {
                if (released || IsDisposed || Disposing || activeNavigationId != e.NavigationId) return;
                navigationReady = e.IsSuccess;
                if(e.IsSuccess)
                {
                    message.Visible=false;web.Visible=true;web.BringToFront();toolbar.SendToBack();retry.Visible=false;
                }
                else
                {
                    web.Visible=false;message.Text=Loc.T("live.error",e.WebErrorStatus.ToString());
                    message.Visible=true;message.BringToFront();toolbar.SendToBack();retry.Visible=true;
                }
                RefreshToolbarLabels();
            };
            settings.AreHostObjectsAllowed = false;
            settings.IsWebMessageEnabled = false;
            NavigateCurrent();
        }
        catch (Exception ex)
        {
            if (IsDisposed || Disposing) return;
            web.Visible = false;
            message.Text = ex is WebView2RuntimeNotFoundException ? Loc.T("live.noRuntime") : Loc.T("live.error", ex.GetType().Name + ": " + ex.Message);
            message.Visible = true;
            message.BringToFront();
            // Process the bottom dock before the fill error surface.
            toolbar.SendToBack();
        }
    }

    private void SwitchChannel(int index)
    {
        if (index < 0 || index >= channels.Count || IsDisposed) return;
        var chosen = channels[index];
        name = chosen.Name;
        url = chosen.Url;
        Text = Loc.T("app.name") + " — " + name;
        title.Text = name;
        title.AccessibleName = name;
        channelGeneration++;
        activeNavigationId = null;
        navigationReady = false;
        playing = true;
        playPause.Text = "⏸";
        RefreshToolbarLabels();
        if (web.CoreWebView2 is not null) NavigateCurrent();
    }

    private void NavigateCurrent()
    {
        if(released||IsDisposed||Disposing||web.CoreWebView2 is null)return;
        if(!AllowsLiveNavigation(url))return;
        try
        {
            retry.Visible=false;
            message.Visible=false;web.Visible=true;web.BringToFront();toolbar.SendToBack();
            navigationReady=false;RefreshToolbarLabels();
            web.CoreWebView2.Navigate(url);
        }
        catch(Exception ex) when(ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            web.Visible=false;message.Text=Loc.T("live.error",ex.GetType().Name);
            message.Visible=true;message.BringToFront();toolbar.SendToBack();retry.Visible=true;
        }
    }

    private async Task TogglePlayAsync()
    {
        if (released || !navigationReady || toggling || web.CoreWebView2 is null) return;
        var generation = channelGeneration;
        toggling = true;
        RefreshToolbarLabels();
        try
        {
            // Only the top-level page's existing video is controlled; do not assume an iframe is accessible.
            var script = "(function(){var v=document.querySelector('video');if(!v)return 'none';if(v.paused){var p=v.play();if(p&&p.catch)p.catch(function(){});}else v.pause();return v.paused?'paused':'playing';})()";
            var result = await web.CoreWebView2.ExecuteScriptAsync(script);
            if (released || IsDisposed || Disposing || generation != channelGeneration) return;
            playing = PlaybackState(result) ?? playing;
            playPause.Text = playing ? "⏸" : "▶";
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
        }
        finally
        {
            toggling = false;
            if (!released && !IsDisposed && !Disposing) RefreshToolbarLabels();
        }
    }

    internal static bool? PlaybackState(string? json) => json switch
    {
        "\"playing\"" => true,
        "\"paused\"" => false,
        _ => null
    };

    private void ToggleMaximize()
    {
        if (!maximized)
        {
            normalBounds = Bounds;
            maximized = true;
            Bounds = Screen.FromControl(this).Bounds;
            maximize.Text = "⤡";
            title.Padding = new Padding(16, 0, 0, 0);
        }
        else
        {
            maximized = false;
            Bounds = MapDetailForm.FitBounds(Screen.FromRectangle(normalBounds).WorkingArea, normalBounds);
            maximize.Text = "⤢";
            title.Padding = new Padding(14, 0, 0, 0);
        }
        RefreshToolbarLabels();
        ApplyShape();
        Invalidate();
    }

    private void RefreshToolbarLabels()
    {
        playPause.Enabled = navigationReady && !toggling;
        playPause.AccessibleName = Loc.T(playing ? "live.pause" : "live.play");
        maximize.AccessibleName = Loc.T(maximized ? "live.restore" : "live.maximize");
        actionTips.SetToolTip(playPause, playPause.AccessibleName);
        actionTips.SetToolTip(maximize, maximize.AccessibleName);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW: not in Alt+Tab
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.MarkNoSnap(Handle);
    }

    protected override void Dispose(bool disposing)
    {
        var release = disposing && !released;
        if (release)
        {
            released = true;
            channelGeneration++;
            Theme.Changed -= ApplyLook;
            actionTips.Dispose();
            web.Dispose();
        }
        try { base.Dispose(disposing); }
        finally
        {
            if (release) { actionFont.Dispose(); bodyFont.Dispose(); }
        }
    }
}
