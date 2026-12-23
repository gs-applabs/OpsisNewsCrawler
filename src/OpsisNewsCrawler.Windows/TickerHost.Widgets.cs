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

    private void CloseStandaloneWidgets()
    {
        foreach (var form in standaloneWidgets.Values.ToArray()) form.Dispose();
        standaloneWidgets.Clear();
    }
}
