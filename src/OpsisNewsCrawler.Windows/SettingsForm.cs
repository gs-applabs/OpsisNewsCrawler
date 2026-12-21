using OpsisNewsCrawler.Core;
namespace OpsisNewsCrawler.Windows;

/// <summary>Standalone settings window: just a frame around <see cref="SettingsPanel"/>.</summary>
public sealed class SettingsForm : Form
{
    private readonly SettingsPanel panel;
    private readonly Icon staticIcon;
    private readonly TickerHost host;
    private Icon[]? iconFrames;
    private volatile bool iconFramesStale;
    private int iconFrame;
    private readonly System.Windows.Forms.Timer iconTimer = new() { Interval = 60 };

    public SettingsForm(TickerHost host)
    {
        this.host = host;
        Opacity = EffectiveOpacity(host.Config.SettingsOpacityPercent, SystemInformation.HighContrast);
        staticIcon = AppIcon.Get();
        Icon = staticIcon;
        Text = Loc.T("app.name") + " — " + Loc.T("window.settings");
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1180, 760);
        MinimumSize = new Size(900, 620);
        FormBorderStyle = FormBorderStyle.Sizable;
        KeyPreview = true;
        MaximizeBox = false;
        MinimizeBox = false;

        panel = new SettingsPanel(host, showCloseButton: true);
        panel.Applied += () => Opacity = EffectiveOpacity(this.host.Config.SettingsOpacityPercent, SystemInformation.HighContrast);
        Controls.Add(panel);

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                if (panel.ConfirmCloseIfNeeded()) Hide();
                e.Handled = true;
            }
        };

        // The title-bar icon moves like the one in the notification area (only while the window is visible and animation is on).
        LiveIconState.Changed += OnLiveIconChanged;
        iconTimer.Tick += (_, _) =>
        {
            if (iconFramesStale) { iconFramesStale = false; ReleaseIconFrames(); }
            var animate = Visible && host.Config.BarsEnabled;
            if (!animate)
            {
                if (iconFrames is not null && !ReferenceEquals(Icon, staticIcon)) Icon = staticIcon;
                return;
            }
            iconFrames ??= AppIconArt.BuildTrayFrames(Math.Max(16, SystemInformation.SmallIconSize.Width));
            iconFrame = (iconFrame + 1) % iconFrames.Length;
            Icon = iconFrames[iconFrame];
        };
        VisibleChanged += OnIconVisibilityChanged;

        HandleCreated += (_, _) => Theme.ApplyTitleBar(this);
        Theme.Changed += OnThemeChanged;
        OnThemeChanged();

        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                if (panel.ConfirmCloseIfNeeded()) Hide();
            }
        };
    }

    private void OnLiveIconChanged() => iconFramesStale = true;

    private void OnIconVisibilityChanged(object? sender, EventArgs e)
    {
        if (Disposing || IsDisposed) return;
        if (Visible) iconTimer.Start();
        else { iconTimer.Stop(); ReleaseIconFrames(); }
    }

    private void ReleaseIconFrames()
    {
        if (iconFrames is null) return;
        Icon = staticIcon;
        foreach (var frame in iconFrames) frame.Dispose();
        iconFrames = null;
        iconFrame = 0;
    }

    internal static double EffectiveOpacity(int percent, bool highContrast) =>
        highContrast ? 1.0 : Math.Clamp(percent, 60, 100) / 100.0;

    private void OnThemeChanged()
    {
        if (IsDisposed || Disposing) return;
        BackColor = SystemInformation.HighContrast ? SystemColors.Window : Theme.Background;
        ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Text;
        Theme.ApplyTitleBar(this);
    }

    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        if (host is null || IsDisposed || Disposing) return;
        Opacity = EffectiveOpacity(host.Config.SettingsOpacityPercent, SystemInformation.HighContrast);
        OnThemeChanged();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Theme.Changed -= OnThemeChanged;
            LiveIconState.Changed -= OnLiveIconChanged;
            VisibleChanged -= OnIconVisibilityChanged;
            iconTimer.Stop();
            iconTimer.Dispose();
            ReleaseIconFrames();
        }
        base.Dispose(disposing);
    }

    public void FlushPendingChanges() => panel.FlushPendingChanges();

    public void SelectTab(int index) => panel.SelectTab(index);

    /// <summary>Test helper (--snapshot): saves every tab as a PNG without needing the window to be visible on screen.</summary>
    public void SaveSnapshots(string folder)
    {
        Directory.CreateDirectory(folder);
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-4000, 0);
        panel.LoadFromConfig();
        Show();
        for (var i = 0; i < panel.TabCount; i++)
        {
            panel.SelectTab(i);
            Application.DoEvents();
            Thread.Sleep(450);
            Application.DoEvents();
            using var bmp = new Bitmap(Width, Height);
            DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
            bmp.Save(Path.Combine(folder, $"tab{i}.png"));
        }
        foreach (var section in new[] { "license", "history" })
        {
            if (!panel.SelectPage(section)) continue;
            Application.DoEvents();
            using var bmp = new Bitmap(Width, Height);
            DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
            bmp.Save(Path.Combine(folder, $"about-{section}.png"));
        }
        Hide();
    }

    /// <summary>The header icon of the open settings window, or an empty rectangle.</summary>
    public Rectangle HeaderIconScreenRect() => Visible && WindowState != FormWindowState.Minimized ? panel.BadgeScreenRect() : Rectangle.Empty;

    public void ShowSettings()
    {
        panel.LoadFromConfig();
        Opacity = EffectiveOpacity(host.Config.SettingsOpacityPercent, SystemInformation.HighContrast);
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        // The ticker never takes focus, so Windows may refuse to bring this window forward;
        // toggling TopMost forces it to the front without leaving it always-on-top.
        TopMost = true;
        Show();
        Activate();
        TopMost = false;
    }
}
