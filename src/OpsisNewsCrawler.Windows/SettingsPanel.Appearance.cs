using OpsisNewsCrawler.Core;
using System.ComponentModel;

namespace OpsisNewsCrawler.Windows;

/// <summary>P0 extracted Appearance settings pages. Shares the existing instance fields and theme infrastructure.</summary>
public sealed partial class SettingsPanel
{
    private Control BuildLook()
    {
        var page = NewPage(out var flow);
        themeMode = new FlatComboBox { Width = 300 };
        themeMode.SetItems(new[] { L("theme.system"), L("theme.light"), L("theme.dark") }.Concat(Theme.NamedThemes).Concat(host.HostedByOpsis ? new[] { L("theme.host") } : Array.Empty<string>()).ToArray(), 0);
        themeRow = Row(L("lbl.theme"), themeMode, 240);
        flow.Controls.Add(themeRow);
        themeAccent = new FlatToggle { RowWidth = 600, Text = L("chk.themeAccent") };
        flow.Controls.Add(themeAccent);

        opacity = new FlatSlider { Width = 300 };
        opacity.SetRange(30, 100);
        opacity.AccessibleName = L("lbl.transparency");
        opacityLabel = new Label { AutoSize = false, Width = 60, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
        var op = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        op.Controls.Add(opacity);
        op.Controls.Add(opacityLabel);
        flow.Controls.Add(Row(L("lbl.transparency"), op, 240));
        opacity.ValueChanged += (_, _) => opacityLabel.Text = $"{opacity.Value} %";

        barColor = new FlatComboBox { Width = 470 };
        barColor.SetItems(new[] { L("color.theme"), L("color.lightblue"), L("color.accent"), L("color.custom") }, 0);
        barSwatch = new FlatSwatch { AccessibleName = L("lbl.barColor") + " — " + L("color.custom") };
        var barColorRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        barColorRow.Controls.Add(barColor);
        barColorRow.Controls.Add(barSwatch);
        var mainAppearance = new FlatCard(L("card.mainBar"));
        var mainFlow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        mainFlow.Controls.Add(Row(L("lbl.barColor"), barColorRow, 205));

        taskbarColor = new FlatComboBox { Width = 470 };
        taskbarColor.SetItems(new[] { L("color.taskbar"), L("color.lightblue"), L("color.accent"), L("color.custom") }, 0);
        taskbarSwatch = new FlatSwatch { AccessibleName = L("lbl.taskbarBarColor") + " — " + L("color.custom") };
        var taskbarColorRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        taskbarColorRow.Controls.Add(taskbarColor);
        taskbarColorRow.Controls.Add(taskbarSwatch);
        var taskbarAppearance = new FlatCard(L("card.taskbar"));
        var taskbarFlow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        taskbarFlow.Controls.Add(Row(L("lbl.taskbarBarColor"), taskbarColorRow, 205));
        var materials = new[] { L("backdrop.acrylic"), L("backdrop.blur"), L("backdrop.gradient") };
        barBackdrop = new FlatComboBox { Width = 470 };
        barBackdrop.SetItems(materials, 0);
        mainFlow.Controls.Add(Row(L("lbl.barBackdrop"), barBackdrop, 205));
        taskbarBackdrop = new FlatComboBox { Width = 470 };
        taskbarBackdrop.SetItems(materials, 1);
        taskbarFlow.Controls.Add(Row(L("lbl.taskbarBackdrop"), taskbarBackdrop, 205));
        taskbarFlow.Controls.Add(Note(L("note.taskbarMaterial"), 700));
        mainAppearance.Controls.Add(mainFlow);
        taskbarAppearance.Controls.Add(taskbarFlow);
        flow.Controls.Add(mainAppearance);
        flow.Controls.Add(taskbarAppearance);
        flow.Controls.Add(Note(L("note.backdrop"), 640));
        barColor.SelectedIndexChanged += (_, _) => barSwatch.Enabled = barColor.SelectedIndex == 3;
        taskbarColor.SelectedIndexChanged += (_, _) => taskbarSwatch.Enabled = taskbarColor.SelectedIndex == 3;

        windowOpacity = new FlatSlider { Width = 300 };
        windowOpacity.SetRange(60, 100);
        windowOpacity.AccessibleName = L("lbl.windowOpacity");
        windowOpacityLabel = new Label { AutoSize = false, Width = 60, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
        var wop = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        wop.Controls.Add(windowOpacity);
        wop.Controls.Add(windowOpacityLabel);
        windowOpacityRow = Row(L("lbl.windowOpacity"), wop, 240);
        windowOpacity.ValueChanged += (_, _) =>
        {
            windowOpacityLabel.Text = $"{windowOpacity.Value} %";
            // live preview on the settings window itself
            if (!loading && FindForm() is { } form && form.Parent is null && !HostThemeLocked) form.Opacity = SettingsForm.EffectiveOpacity(windowOpacity.Value, SystemInformation.HighContrast);
        };
        flow.Controls.Add(windowOpacityRow);

        edgeFade = new FlatToggle { RowWidth = 600, Text = L("chk.edgeFade") };
        flow.Controls.Add(edgeFade);
        flow.Controls.Add(Note(L("note.transparency"), 640));
        themeNote = Note("", 640);
        flow.Controls.Add(themeNote);
        flow.Controls.Add(BuildTextAndSize());

        var presetsCard = new FlatCard(L("p2.presets.title"));
        var presetsRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true };
        foreach (var preset in VisualPresetPolicy.All)
        {
            var button = new FlatButton { Text = L("p2.presets." + preset.Key) };
            button.AccessibleName = button.Text;
            button.Click += (_, _) => ApplyVisualPreset(preset);
            transientControls.Add(button);
            presetsRow.Controls.Add(button);
        }
        presetsCard.Controls.Add(presetsRow);
        flow.Controls.Add(presetsCard);
        return page;
    }

    private void ApplyVisualPreset(VisualPreset selected)
    {
        if (loading) return;
        // Hosted mode must never replace the parent application's theme.
        if (!HostThemeLocked && !host.HostedByOpsis) themeMode.SelectSilently(ThemeIndex(selected.ThemeName));
        barBackdrop.SelectSilently(selected.Backdrop == "blur" ? 1 : selected.Backdrop == "gradient" ? 2 : 0);
        opacity.Value = selected.Opacity;
        opacityLabel.Text = $"{selected.Opacity} %";
        edgeFade.Checked = selected.EdgeFade;
        textShadow.Checked = selected.Shadow;
        textColorMode.SelectSilently(selected.AutoText ? 0 : 1);
        UpdatePreview();
        MarkDirty();
    }

    // ---- "History flow": the text feeds that plugins register (for example "On this day") ----------------------------------------------------

    private Control BuildTextAndSize()
    {
        using (var installed = new System.Drawing.Text.InstalledFontCollection())
            fontNames = installed.Families.Select(f => f.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        var items = new[] { L("text.defaultFont") }.Concat(fontNames).ToArray();

        var card = new FlatCard(L("text.card"));
        var inner = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        inner.Controls.Add(Note(L("text.note"), 700));

        textColorMode = new FlatComboBox { Width = 380 };
        textColorMode.SetItems(new[] { L("text.color.auto"), L("text.color.fixed") }, 0);
        inner.Controls.Add(Row(L("text.color"), textColorMode, 260));
        inner.Controls.Add(Note(L("text.color.note"), 700));
        textShadow = new FlatToggle { RowWidth = 600, Text = L("text.shadow") };
        inner.Controls.Add(textShadow);

        void Bar(string title, out FlatComboBox font, out FlatNumber pct, out FlatToggle? auto, out FlatNumber? height)
        {
            inner.Controls.Add(new Label { Text = title, AutoSize = true, Margin = new Padding(0, 10, 0, 2), Font = new Font(Font, FontStyle.Bold) });
            font = new FlatComboBox { Width = 300 };
            font.SetItems(items, 0);
            inner.Controls.Add(Row(L("text.font"), font, 260));
            pct = new FlatNumber();
            pct.Configure(AppConfig.MinFontPercent, AppConfig.MaxFontPercent, 5);
            inner.Controls.Add(Row(L("text.size"), pct, 260));
            auto = null; height = null;
        }

        Bar(L("card.mainBar"), out mainFont, out mainFontPct, out _, out _);
        mainHeightAuto = new FlatToggle { RowWidth = 600, Text = L("text.heightAuto") };
        mainHeight = new FlatNumber(); mainHeight.Configure(24, 200, 2);
        mainHeightAuto.CheckedChanged += (_, _) => mainHeight.Enabled = !mainHeightAuto.Checked;
        inner.Controls.Add(mainHeightAuto);
        inner.Controls.Add(Row(L("text.height"), mainHeight, 260));

        Bar(L("card.secondBar"), out secondFont, out secondFontPct, out _, out _);
        inner.Controls.Add(Note(L("text.secondHeight"), 700));

        Bar(L("speed.mini"), out miniFont, out miniFontPct, out _, out _);
        inner.Controls.Add(Note(L("text.miniHeight"), 700));

        Bar(L("text.monitors"), out monitorFont, out monitorFontPct, out _, out _);
        monitorHeightAuto = new FlatToggle { RowWidth = 600, Text = L("text.heightAuto") };
        monitorHeight = new FlatNumber(); monitorHeight.Configure(24, 200, 2);
        monitorHeightAuto.CheckedChanged += (_, _) => monitorHeight.Enabled = !monitorHeightAuto.Checked;
        inner.Controls.Add(monitorHeightAuto);
        inner.Controls.Add(Row(L("text.height"), monitorHeight, 260));

        card.Controls.Add(inner);
        return card;
    }

    private int FontIndex(string family) => string.IsNullOrWhiteSpace(family) ? 0 : Math.Max(0, fontNames.FindIndex(n => string.Equals(n, family, StringComparison.OrdinalIgnoreCase)) + 1);

    private string FontAt(FlatComboBox combo) => combo.SelectedIndex > 0 && combo.SelectedIndex - 1 < fontNames.Count ? fontNames[combo.SelectedIndex - 1] : "";
}
