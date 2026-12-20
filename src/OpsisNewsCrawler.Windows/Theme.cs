using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// All colours of the crawler UI in one place. Standalone it follows the Windows light/dark setting (or the user's choice);
/// hosted by Opsis the host pushes its own tokens with <see cref="SetColors"/> so both look identical.
/// </summary>
public static class Theme
{
    public static event Action? Changed;
    /// <summary>Fired only when the cached host accent changes while the
    /// Crawler uses its own theme. Widgets listening here repaint in place.</summary>
    public static event Action? HostAccentChanged;

    // The Opsis 2.8 loader shares Opsis.UI across all plugin load contexts.
    // Do not replace the host's singleton theme with this plugin's adapter.
    internal static bool UsesHostSharedTheme =>
        AppDomain.CurrentDomain.GetAssemblies().Any(a =>
            string.Equals(a.GetName().Name, "Opsis", StringComparison.OrdinalIgnoreCase));

    static Theme()
    {
        if (!UsesHostSharedTheme) OpsisTheme.Use(new SharedTokens());
    }

    private static (Palette Palette, double Opacity)? lastAnnounced;

    private static void AnnouncePaletteChanged()
    {
        var next = (new Palette(IsDark, Background, Surface, Border, Text, TextMuted, Accent), Opacity);
        if (lastAnnounced == next) return;
        var paletteChanged = lastAnnounced is null || lastAnnounced.Value.Palette != next.Item1;
        lastAnnounced = next;
        Changed?.Invoke();
        if (paletteChanged && !UsesHostSharedTheme) OpsisTheme.NotifyChanged();
    }

    /// <summary>What the shared controls of Opsis.UI read: always the current values of this class (no copy).</summary>
    private sealed class SharedTokens : IOpsisTheme
    {
        public bool IsDark => Theme.IsDark;
        public Color Background => Theme.Background;
        public Color Surface => Theme.Surface;
        public Color Border => Theme.Border;
        public Color Text => Theme.Text;
        public Color TextMuted => Theme.TextMuted;
        public Color Accent => Theme.Accent;
    }

    public static bool IsDark { get; private set; } = true;
    public static Color Background { get; private set; } = Color.FromArgb(17, 24, 36);
    public static Color Surface { get; private set; } = Color.FromArgb(29, 40, 56);
    public static Color Border { get; private set; } = Color.FromArgb(71, 88, 110);
    public static Color Text { get; private set; } = Color.FromArgb(241, 245, 251);
    public static Color TextMuted { get; private set; } = Color.FromArgb(185, 202, 222);
    public static Color Accent { get; private set; } = Color.FromArgb(0, 188, 212);

    /// <summary>Window opacity 0.3 - 1.0 for the ticker strip.</summary>
    public static double Opacity { get; private set; } = .94;
    internal static double NormalizeOpacity(double requested, double previous) =>
        double.IsFinite(requested) ? Math.Clamp(requested, .3, 1.0) :
        double.IsFinite(previous) ? Math.Clamp(previous, .3, 1.0) : .94;

    // The colours the host (Opsis) pushed. They are used ONLY when the user chose "host" (Follow Opsis): the crawler's own themes
    // (Windows / light / dark / Midnight / Forest / Dawn / Contrast) are independent of Opsis.
    private static Palette? hostPalette;
    public static Color HostAccent => hostPalette?.Accent ?? Accent;
    private static string currentMode = "system";

    private static bool followAccent;

    /// <summary>The theme names that are the same as in Opsis (full palettes with their own accent): the shared theme file of Opsis.UI.</summary>
    public static readonly string[] NamedThemes = OpsisThemes.Named.ToArray();

    private sealed record Palette(bool Dark, Color Background, Color Surface, Color Border, Color Text, Color Muted, Color Accent);

    // The palettes live in Opsis.UI (OpsisThemes), the same file for Opsis, the Crawler and Appearance.
    private static Palette? Named(string name) =>
        Array.Exists(NamedThemes, n => n == name) && OpsisThemes.TryGet(name) is { } p
            ? new Palette(p.IsDark, p.Background, p.Surface, p.Border, p.Text, p.TextMuted, p.Accent)
            : null;

    /// <summary>
    /// "system", "light", "dark" or one of <see cref="NamedThemes"/>. <paramref name="useWindowsAccent"/> takes the accent colour from Windows
    /// (like Opsis' "follow Windows accent"). Ignored for the colours once a host (Opsis) has supplied its own; only the transparency is kept.
    /// </summary>
    public static void SetMode(string mode, double opacity, bool? useWindowsAccent = null)
    {
        Opacity = NormalizeOpacity(opacity, Opacity);
        if (useWindowsAccent is { } flag) followAccent = flag;
        currentMode = (mode ?? "system");
        if (currentMode == "host" && hostPalette is { } hp) { ApplyHost(hp); return; }
        if (Named(currentMode) is { } p)
        {
            IsDark = p.Dark;
            Background = p.Background; Surface = p.Surface; Border = p.Border; Text = p.Text; TextMuted = p.Muted;
            Accent = followAccent ? WindowsAccent() ?? p.Accent : p.Accent;
            AnnouncePaletteChanged();
            return;
        }
        var dark = currentMode.ToLowerInvariant() switch
        {
            "dark" => true,
            "light" => false,
            _ => !SystemUsesLightTheme()
        };
        ApplyPalette(dark);
    }

    [DllImport("dwmapi.dll")] private static extern int DwmGetColorizationColor(out uint colorizationColor, out bool opaqueBlend);

    private static Color? WindowsAccent()
    {
        try { return DwmGetColorizationColor(out var argb, out _) == 0 ? Color.FromArgb(255, (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb) : null; }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }
    /// <summary>Host (Opsis) supplies its own colours.</summary>
    public static void SetColors(bool dark, Color background, Color surface, Color border, Color text, Color textMuted, Color accent, double opacity)
    {
        var previousAccent = hostPalette?.Accent;
        var previousOpacity = Opacity;
        hostPalette = new Palette(dark, background, surface, border, text, textMuted, accent);
        Opacity = NormalizeOpacity(opacity, Opacity);
        if (currentMode == "host") ApplyHost(hostPalette);
        else
        {
            // Hosted opacity still changes the rendered ticker even when the
            // independent palette stays selected. Announce only a real change.
            if (previousOpacity != Opacity) AnnouncePaletteChanged();
            if (previousAccent != accent) HostAccentChanged?.Invoke();
        }
    }

    private static void ApplyHost(Palette p)
    {
        IsDark = p.Dark;
        Background = p.Background; Surface = p.Surface; Border = p.Border; Text = p.Text; TextMuted = p.Muted; Accent = p.Accent;
        AnnouncePaletteChanged();
    }

    private static void ApplyPalette(bool dark)
    {
        IsDark = dark;
        Accent = followAccent ? WindowsAccent() ?? Color.FromArgb(0, 188, 212) : Color.FromArgb(0, 188, 212);
        if (dark)
        {
            Background = Color.FromArgb(17, 24, 36);
            Surface = Color.FromArgb(29, 40, 56);
            Border = Color.FromArgb(71, 88, 110);
            Text = Color.FromArgb(241, 245, 251);
            TextMuted = Color.FromArgb(185, 202, 222);
        }
        else
        {
            Background = Color.FromArgb(241, 246, 251);
            Surface = Color.FromArgb(255, 255, 255);
            Border = Color.FromArgb(191, 207, 222);
            Text = Color.FromArgb(21, 36, 54);
            TextMuted = Color.FromArgb(70, 90, 112);
        }
        AnnouncePaletteChanged();
    }

    public static bool SystemUsesLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is int v && v == 1;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Colours a control tree with the current theme.</summary>
    public static void Apply(Control root) => ApplyCore(root, Background);

    private static void ApplyCore(Control c, Color back)
    {
        if (c.IsDisposed || c.Disposing) return;
        switch (c)
        {
            case FlatCard card:
                card.BackColor = back;
                card.ForeColor = Text;
                foreach (var child in card.Controls.Cast<Control>().ToArray())
                    if (child.Parent == card) ApplyCore(child, Surface);
                return;
            case FlatNumber or FlatText or FlatButton or FlatCheckBox or FlatComboBox or FlatSlider or FlatSwatch:
                c.BackColor = back; // drawn by themselves; they use the parent's colour for their corners
                c.ForeColor = Text;
                return;
            case ComboBox combo:
                combo.BackColor = Surface;
                combo.ForeColor = Text;
                combo.FlatStyle = FlatStyle.Flat;
                if (combo.DropDownStyle != ComboBoxStyle.Simple && combo.DrawMode == DrawMode.Normal)
                {
                    combo.DrawMode = DrawMode.OwnerDrawFixed;
                    combo.DrawItem += DrawThemedComboItem;
                }
                combo.Invalidate();
                return;
            case FlatList list:
                StyleScrollbars(list);
                list.BackColor = Surface;
                list.ForeColor = Text;
                list.Invalidate();
                return;
            case TextBox tb when Equals(tb.Tag, "surface"):
                tb.BackColor = Surface;
                tb.ForeColor = Text;
                return;
        }

        if (c is ScrollableControl { AutoScroll: true } or TextBox { Multiline: true }) StyleScrollbars(c);
        var surface = Equals(c.Tag, "surface");
        c.BackColor = surface ? Surface : back;
        c.ForeColor = Equals(c.Tag, "muted") ? TextMuted : Text;
        var childBack = surface ? Surface : back;
        // BackColor/ForeColor and layout callbacks can replace a control during the walk.
        foreach (var child in c.Controls.Cast<Control>().ToArray())
            if (child.Parent == c) ApplyCore(child, childBack);
        c.Invalidate();
    }

    private static void DrawThemedComboItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox combo) return;
        bool selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        var back = selected ? SystemColors.Highlight : Surface;
        var fore = selected ? SystemColors.HighlightText : combo.Enabled ? Text : TextMuted;
        using var fill = new SolidBrush(back);
        e.Graphics.FillRectangle(fill, e.Bounds);
        if (e.Index >= 0 && e.Index < combo.Items.Count)
        {
            int pad = Math.Max(2, 8 * combo.DeviceDpi / 96);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            flags |= combo.RightToLeft == RightToLeft.Yes ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left;
            TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), combo.Font,
                new Rectangle(e.Bounds.X + pad, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 2 * pad), e.Bounds.Height), fore, flags);
        }
        if ((e.State & DrawItemState.Focus) != 0 && (e.State & DrawItemState.NoFocusRect) == 0) e.DrawFocusRectangle();
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string? appName, string? idList);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> ScrollHooked = new();

    /// <summary>Dark (or light) scroll bars, like Opsis. Safe to call repeatedly.</summary>
    public static void StyleScrollbars(Control c)
    {
        void Set()
        {
            try { SetWindowTheme(c.Handle, IsDark ? "DarkMode_Explorer" : "Explorer", null); }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        }
        if (c.IsHandleCreated) Set();
        if (ScrollHooked.TryGetValue(c, out _)) return;
        ScrollHooked.Add(c, new object());
        c.HandleCreated += (_, _) => Set();
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Dark/light title bar for a top-level window (Windows 10 2004+/11).</summary>
    public static void ApplyTitleBar(Form form)
    {
        if (!form.IsHandleCreated) return;
        var value = IsDark ? 1 : 0;
        try { DwmSetWindowAttribute(form.Handle, 20, ref value, sizeof(int)); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }
}
