using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

public sealed partial class TickerHost
{
    // Standalone utility windows only. Spectrum retains exclusive ownership of
    // persistent desktop widget placement when this crawler is a plugin.
    private readonly Dictionary<string, Form> standaloneWidgets = new(StringComparer.OrdinalIgnoreCase);

    public Form? ShowStandaloneWidget(string kind)
    {
        if (disposed || !started || HostedByOpsis || !WidgetStudio.Kinds.Contains(kind, StringComparer.Ordinal))
            return null;
        if (standaloneWidgets.TryGetValue(kind, out var existing) && !existing.IsDisposed)
        {
            if (existing.WindowState == FormWindowState.Minimized)
                existing.WindowState = FormWindowState.Normal;
            existing.Show();
            existing.Activate();
            return existing;
        }
        var panel = new CrawlerWidgetPanel(this, kind);
        var form = new Form
        {
            Name = "crawler-widget-" + kind, StartPosition = FormStartPosition.CenterScreen,
            Size = new Size(420, 400), MinimumSize = new Size(260, 200),
            AutoScaleMode = AutoScaleMode.Dpi, ShowInTaskbar = true
        };
        form.Controls.Add(panel);
        // Existing standalone utility only: no automatic open, extra renderer,
        // host placement write, or new settings store.
        var screens = Screen.AllScreens.OrderByDescending(s => s.Primary).Select(s => s.WorkingArea).ToArray();
        Config.StandaloneWidgetPlacements.TryGetValue(kind, out var saved);
        if (screens.Length > 0)
        {
            var bounds = WidgetWindowPlacement.Resolve(saved, screens, form.Size);
            form.StartPosition = FormStartPosition.Manual;
            form.MinimumSize = new Size(Math.Min(form.MinimumSize.Width, bounds.Width),
                Math.Min(form.MinimumSize.Height, bounds.Height));
            form.Bounds = bounds;
        }
        void Localize()
        {
            if (form.IsDisposed || form.Disposing) return;
            if (form.InvokeRequired)
            {
                if (form.IsHandleCreated)
                    try { form.BeginInvoke(new Action(Localize)); }
                    catch (InvalidOperationException) { }
                return;
            }
            form.Text = WidgetStudio.Title(kind) + " — " + Loc.T("app.name");
            form.RightToLeft = Loc.IsRtl ? RightToLeft.Yes : RightToLeft.No;
            form.RightToLeftLayout = Loc.IsRtl;
        }
        Localize();
        Loc.Changed += Localize;
        form.Resize += (_, _) => panel.Visible = form.WindowState != FormWindowState.Minimized;
        form.FormClosing += (_, e) =>
        {
            if (!e.Cancel && RememberStandaloneWidget(kind, form)) SaveConfig();
        };
        form.Disposed += (_, _) =>
        {
            Loc.Changed -= Localize;
            if (standaloneWidgets.TryGetValue(kind, out var current) && ReferenceEquals(form, current))
                standaloneWidgets.Remove(kind);
        };
        standaloneWidgets[kind] = form;
        try { form.Show(); form.Activate(); return form; }
        catch { form.Dispose(); throw; }
    }

    private bool RememberStandaloneWidget(string kind, Form form)
    {
        if (HostedByOpsis || form.IsDisposed || !form.IsHandleCreated) return false;
        var normal = form.WindowState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds;
        var placement = WidgetWindowPlacement.Capture(normal);
        if (placement is null) return false;
        if (Config.StandaloneWidgetPlacements.TryGetValue(kind, out var previous) && previous == placement)
            return false;
        Config.StandaloneWidgetPlacements[kind] = placement;
        return true;
    }

    private void CloseStandaloneWidgets()
    {
        bool changed = false;
        foreach (var pair in standaloneWidgets.ToArray())
        {
            changed |= RememberStandaloneWidget(pair.Key, pair.Value);
            pair.Value.Dispose();
        }
        standaloneWidgets.Clear();
        if (changed) SaveConfig(); // one existing atomic settings write at shutdown, not per resize tick
    }
}
