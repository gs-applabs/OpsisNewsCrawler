using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Diagnostics;

namespace OpsisNewsCrawler.Windows;

/// <summary>One owner of map-window chrome, WebView security, tile identity and disposal.
/// Derived forms own data markup and explicit external-link policy, not another browser lifecycle.</summary>
internal abstract class MapDetailForm : Form
{
    private const int ToolbarHeight = 44;
    private const string TileReferer = "https://github.com/gs-applabs/OpsisNewsCrawler";
    private readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(30, 30, 30) };
    private readonly Panel toolbar = new() { Dock = DockStyle.Bottom, Height = ToolbarHeight };
    private readonly FlatButton maximize = new(), close = new(), retry = new();
    private readonly Label title = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };
    private readonly Label message = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Visible = false };
    private readonly Font bodyFont = new("Segoe UI", 9.5f);
    private readonly Font buttonFont = new("Segoe UI Symbol", 11f);
    private readonly string html;
    private readonly Func<Exception,string> errorText;
    private Rectangle normalBounds;
    private bool maximized, closing, released;

    protected MapDetailForm(string html, string windowTitle, string toolbarTitle, Rectangle anchorBar,
        int width, int contentHeight, Func<Exception,string> errorText)
    {
        // Generated maps have no remote page content: only the pinned Leaflet assets and tiles.
        this.html = html.Replace("<head>", "<head><meta http-equiv='Content-Security-Policy' content=\"default-src 'none'; script-src 'unsafe-inline' https://unpkg.com; style-src 'unsafe-inline' https://unpkg.com; img-src data: https://unpkg.com https://tile.openstreetmap.org; connect-src 'none'; frame-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'\">", StringComparison.Ordinal);
        this.errorText = errorText;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Text = windowTitle;
        Icon = AppIcon.Get();
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = bodyFont;
        KeyPreview = true;
        toolbar.Height=Math.Max(ToolbarHeight,ToolbarHeight*DeviceDpi/96);
        var height=contentHeight+toolbar.Height;
        var screen = Screen.FromRectangle(anchorBar).WorkingArea;
        normalBounds = InitialBounds(screen, anchorBar, width, height);
        Bounds = normalBounds;
        maximize.Text = "⤢";
        maximize.AccessibleName = OpsisNewsCrawler.Core.Loc.T("live.maximize");
        close.Text = "✕";
        close.AccessibleName = OpsisNewsCrawler.Core.Loc.T("btn.close");
        retry.Text="↻";retry.Visible=false;
        retry.AccessibleName=OpsisNewsCrawler.Core.Loc.T("tray.refresh");
        retry.Click+=(_,_)=>NavigateMap();
        foreach (var b in new[] { maximize, close, retry })
        {
            b.Padding = new Padding(10, 3, 10, 3);
            b.Font = buttonFont;
            b.Margin = new Padding(0, 6, 6, 6);
        }
        maximize.Click += (_, _) => ToggleMaximize();
        close.Click += (_, _) => Close();
        title.Text = toolbarTitle;
        title.ForeColor = Theme.TextMuted;
        title.BackColor = Theme.Surface;
        title.Dock = DockStyle.Fill;
        title.Padding = new Padding(14, 0, 0, 0);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 0, 8, 0), BackColor = Theme.Surface };
        buttons.Controls.AddRange(new Control[] { maximize, retry, close });
        toolbar.BackColor = Theme.Surface;
        toolbar.Controls.Add(buttons);
        toolbar.Controls.Add(title);
        message.ForeColor = Theme.TextMuted;
        Controls.Add(message);
        Controls.Add(web);
        Controls.Add(toolbar);
        toolbar.SendToBack();web.BringToFront();
        DpiChanged+=(_,_)=>toolbar.Height=Math.Max(ToolbarHeight,ToolbarHeight*DeviceDpi/96);
        Theme.Changed+=ApplyLook;ApplyLook();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Escape) return;
            if (maximized) ToggleMaximize(); else Close();
        };
        Load += async (_, _) => await StartAsync();
    }

    internal static Rectangle InitialBounds(Rectangle area, Rectangle anchor, int width, int height)
    {
        width = Math.Clamp(width, 1, Math.Max(1, area.Width));
        height = Math.Clamp(height, 1, Math.Max(1, area.Height));
        var y = anchor.Top - height;
        if (y < area.Top) y = anchor.Bottom;
        return FitBounds(area, new Rectangle(area.Right - width, y, width, height));
    }

    internal static Rectangle FitBounds(Rectangle area, Rectangle requested)
    {
        var width = Math.Clamp(requested.Width, 1, Math.Max(1, area.Width));
        var height = Math.Clamp(requested.Height, 1, Math.Max(1, area.Height));
        return new Rectangle(Math.Clamp(requested.X, area.Left, Math.Max(area.Left, area.Right - width)),
            Math.Clamp(requested.Y, area.Top, Math.Max(area.Top, area.Bottom - height)), width, height);
    }

    internal virtual bool AllowsExternalLink(string? url) => false;

    internal static bool AllowsMapResource(string? url, CoreWebView2WebResourceContext context)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme == "about") return url == "about:blank" && context == CoreWebView2WebResourceContext.Document;
        if (uri.Scheme == "data") return context is CoreWebView2WebResourceContext.Document or CoreWebView2WebResourceContext.Image;
        if (uri.Scheme != "https" || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return false;
        var path = uri.AbsolutePath;
        if (uri.IdnHost == "unpkg.com")
        {
            const string root = "/leaflet@1.9.4/dist/";
            return (context == CoreWebView2WebResourceContext.Script && path == root + "leaflet.js") ||
                   (context == CoreWebView2WebResourceContext.Stylesheet && path == root + "leaflet.css") ||
                   (context == CoreWebView2WebResourceContext.Image &&
                    path.StartsWith(root + "images/", StringComparison.Ordinal) &&
                    path[(root.Length + 7)..] is "marker-icon.png" or "marker-icon-2x.png" or "marker-shadow.png" or "layers.png" or "layers-2x.png");
        }
        return uri.IdnHost == "tile.openstreetmap.org" && context == CoreWebView2WebResourceContext.Image &&
            System.Text.RegularExpressions.Regex.IsMatch(path, @"^/\d{1,2}/\d{1,7}/\d{1,7}\.png$",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    private void OpenLink(string? url)
    {
        if (closing || url is null || !AllowsExternalLink(url)) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private async Task StartAsync()
    {
        try
        {
            if (closing || IsDisposed) return;
            var folder = Path.Combine(OpsisNewsCrawler.Core.CrawlerDataPaths.LocalRoot, "webview2");
            var env = await CoreWebView2Environment.CreateAsync(null, folder);
            if (closing || IsDisposed || web.IsDisposed) return;
            await web.EnsureCoreWebView2Async(env);
            if (closing || IsDisposed || web.IsDisposed) return;
            var core = web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.NewWindowRequested += (_, e) => { e.Handled = true; OpenLink(e.Uri); };
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.NavigationStarting += (_, e) =>
            {
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var target) && target.Scheme is "data" or "about") return;
                e.Cancel = true;
                OpenLink(e.Uri);
            };
            core.FrameNavigationStarting += (_, e) => e.Cancel = true;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
                CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += (_, e) =>
            {
                if (!AllowsMapResource(e.Request.Uri, e.ResourceContext))
                {
                    e.Response = env.CreateWebResourceResponse(new MemoryStream(), 403, "Forbidden", "Content-Type: text/plain");
                    return;
                }
                if (e.ResourceContext == CoreWebView2WebResourceContext.Image &&
                    Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var resource) && resource.IdnHost == "tile.openstreetmap.org")
                {
                    try { e.Request.Headers.SetHeader("Referer", TileReferer); }
                    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { }
                }
            };
            core.NavigationCompleted+=(_,e)=>
            {
                if(closing||IsDisposed||released)return;
                if(e.IsSuccess)return;
                ShowFailure(new InvalidOperationException(e.WebErrorStatus.ToString()),true);
            };
            NavigateMap();
        }
        catch (Exception ex)
        {
            if (closing || IsDisposed || web.IsDisposed) return;
            ShowFailure(ex,web.CoreWebView2 is not null);
        }
    }

    private void ApplyLook()
    {
        if(closing||IsDisposed||released)return;
        var hc=SystemInformation.HighContrast;
        BackColor=hc?SystemColors.Window:Theme.Background;
        ForeColor=hc?SystemColors.WindowText:Theme.Text;
        toolbar.BackColor=title.BackColor=hc?SystemColors.Window:Theme.Surface;
        title.ForeColor=message.ForeColor=ForeColor;
        foreach(Control child in toolbar.Controls)
            if(child is FlowLayoutPanel panel)panel.BackColor=toolbar.BackColor;
        foreach(var button in new[]{maximize,retry,close})
        {button.BackColor=toolbar.BackColor;button.ForeColor=ForeColor;button.Invalidate();}
        Invalidate();
    }

    private void ShowFailure(Exception error,bool canRetry)
    {
        if(closing||IsDisposed||released)return;
        web.Visible=false;message.Text=errorText(error);message.Visible=true;
        message.BringToFront();toolbar.SendToBack();retry.Visible=canRetry;
    }

    private void NavigateMap()
    {
        if(closing||IsDisposed||released||web.CoreWebView2 is null)return;
        try
        {
            retry.Visible=false;message.Visible=false;web.Visible=true;
            web.BringToFront();toolbar.SendToBack();web.CoreWebView2.NavigateToString(html);
        }
        catch(Exception ex) when(ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {ShowFailure(ex,true);}
    }

    internal async Task<string?> SaveSnapshotAsync(string png, int waitMs)
    {
        for (var i = 0; i < 100 && !closing && web.CoreWebView2 is null; i++) await Task.Delay(100);
        if (closing || IsDisposed) return "map closed";
        if (web.CoreWebView2 is null) return message.Visible ? message.Text : "web view not created";
        await Task.Delay(waitMs);
        if (closing || IsDisposed || web.CoreWebView2 is null) return "map closed";
        await using var stream = File.Create(png);
        await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
        return null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (maximized) return;
        using var pen=new Pen(SystemInformation.HighContrast?SystemColors.WindowText:Theme.Accent,3f);
        e.Graphics.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
    }

    private void ToggleMaximize()
    {
        if (!maximized)
        {
            normalBounds = Bounds;
            maximized = true;
            Bounds = Screen.FromControl(this).Bounds;
            maximize.Text = "⤡";
            maximize.AccessibleName = OpsisNewsCrawler.Core.Loc.T("live.restore");
        }
        else
        {
            maximized = false;
            Bounds = FitBounds(Screen.FromRectangle(normalBounds).WorkingArea, normalBounds);
            maximize.Text = "⤢";
            maximize.AccessibleName = OpsisNewsCrawler.Core.Loc.T("live.maximize");
        }
        Invalidate();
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


    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        closing = true;
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        var release = disposing && !released;
        if (release)
        {
            closing = true;
            released = true;
            Theme.Changed-=ApplyLook;
            web.Dispose();
        }
        try { base.Dispose(disposing); }
        finally
        {
            if (release) { buttonFont.Dispose(); bodyFont.Dispose(); }
        }
    }
}
