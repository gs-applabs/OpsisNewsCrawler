using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

/// <summary>P1 Widget Studio for the five existing Opsis widgets. Uses shared
/// FlatCard / FlatToggle / FlatComboBox tokens; no duplicate host controls.</summary>
public sealed partial class SettingsPanel
{
    private readonly Dictionary<string, FlatCheckBox> widgetAccentOptions =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FlatNumber> widgetFontScale =
        new(StringComparer.OrdinalIgnoreCase);
    private FlatComboBox? newsWidgetCategory;
    private FlatCheckBox? newsTopicFilter;
    private List<string> newsWidgetCategoryIds = new();

    private Panel? widgetPreviewSurface;

    // The preview hosts the SAME control as the desktop plugin. It has no
    // independent provider, persistent layout, or desktop window manager.
    internal void CloseWidgetPreview()
    {
        if (widgetPreviewSurface is null || widgetPreviewSurface.IsDisposed) return;
        foreach (Control control in widgetPreviewSurface.Controls.Cast<Control>().ToArray())
            control.Dispose();
        widgetPreviewSurface.Visible = false;
    }

    private Control BuildWidgetStudio()
    {
        var page = NewPage(out var flow);
        flow.Controls.Add(Note(host.HostedByOpsis
            ? Loc.Pick("Για τοποθέτηση στην επιφάνεια εργασίας: OPSIS Spectrum → Widgets → Πρόσθετα widgets εφαρμογών. Εδώ ρυθμίζετε και δοκιμάζετε το πραγματικό περιεχόμενο.",
                "For desktop placement: OPSIS Spectrum → Widgets → Additional app widgets. Configure and test the actual content here.")
            : Loc.Pick("Η ζωντανή προεπισκόπηση λειτουργεί και χωρίς τις μπάρες. Για μόνιμη τοποθέτηση στην επιφάνεια εργασίας χρησιμοποιήστε το OPSIS Spectrum.",
                "Live preview also works with bars hidden. Use OPSIS Spectrum for persistent desktop placement."), 690));
        var previewCard = new FlatCard(Loc.Pick("Ζωντανή προεπισκόπηση widget", "Live widget preview"));
        var previewOptions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var previewKind = new FlatComboBox { Width = 260, Name = "widget-preview-kind" };
        previewKind.SetItems(WidgetStudio.Kinds.Select(k => WidgetStudio.Title(k, Loc.IsGreek)), 0);
        previewKind.AccessibleName = Loc.Pick("Επιλογή widget", "Select widget");
        var openPreview = new FlatButton { Name = "widget-preview-open", Text = Loc.Pick("Εμφάνιση προεπισκόπησης", "Show preview") };
        var closePreview = new FlatButton { Name = "widget-preview-close", Text = Loc.Pick("Κλείσιμο προεπισκόπησης", "Close preview") };
        transientControls.Add(previewKind);
        transientControls.Add(openPreview);
        transientControls.Add(closePreview);
        widgetPreviewSurface = new Panel
        {
            Name = "widget-preview-surface", Width = 600, Height = 260, Visible = false
        };
        openPreview.Click += (_, _) =>
        {
            if (!PageVisible("widgets")) return;
            FlushPendingChanges();
            if (previewKind.SelectedIndex < 0 || previewKind.SelectedIndex >= WidgetStudio.Kinds.Count ||
                widgetPreviewSurface is null || widgetPreviewSurface.IsDisposed) return;
            CloseWidgetPreview();
            widgetPreviewSurface.Controls.Add(new CrawlerWidgetPanel(host, WidgetStudio.Kinds[previewKind.SelectedIndex]));
            widgetPreviewSurface.Visible = true;
        };
        closePreview.Click += (_, _) => CloseWidgetPreview();
        previewOptions.Controls.Add(previewKind);
        var previewActions = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        previewActions.Controls.Add(openPreview);
        previewActions.Controls.Add(closePreview);
        previewOptions.Controls.Add(previewActions);
        previewOptions.Controls.Add(widgetPreviewSurface);
        previewCard.Controls.Add(previewOptions);
        flow.Controls.Add(previewCard);
        // Presets update the five existing widget settings; Opsis still owns
        // monitor placement, widget windows and theme tokens.
        var presetRow = new FlowLayoutPanel
        {
            AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false
        };
        var presetChoice = new FlatComboBox { Width = 270 };
        presetChoice.SetItems(WidgetStudioPresets.Keys.Select(key =>
            WidgetStudioPresets.Title(key, Loc.IsGreek)), 0);
        var applyPreset = new FlatButton
        {
            Text = Loc.IsGreek ? "Εφαρμογή προφίλ widgets" : "Apply widget profile"
        };
        applyPreset.Click += (_, _) =>
        {
            var index = presetChoice.SelectedIndex;
            if (index < 0 || index >= WidgetStudioPresets.Keys.Count) return;
            ApplyWidgetPreset(WidgetStudioPresets.Keys[index]);
            MarkDirty();
        };
        presetRow.Controls.Add(presetChoice);
        presetRow.Controls.Add(applyPreset);
        flow.Controls.Add(Row(Loc.IsGreek ? "Έτοιμα προφίλ" : "Ready-made profiles", presetRow, 230));
        widgetEditors.Clear();
        widgetAccentOptions.Clear();
        widgetFontScale.Clear();
        newsWidgetCategory = null;
        newsTopicFilter = null;
        newsWidgetCategoryIds.Clear();
        foreach (var kind in WidgetStudio.Kinds)
        {
            var card = new FlatCard(WidgetStudio.Title(kind, Loc.IsGreek))
            {
                Tag = "p1-widget-" + kind
            };
            var options = new FlowLayoutPanel
            {
                AutoSize = true, FlowDirection = FlowDirection.TopDown,
                WrapContents = false
            };
            if (kind == "news")
            {
                newsWidgetCategory = new FlatComboBox { Width = 260 };
                var categories = host.Config.Categories
                    .Where(c => WidgetStudio.CleanCategoryId(c.Id).Length > 0)
                    .GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First()).ToList();
                newsWidgetCategoryIds = new List<string> { "" };
                newsWidgetCategoryIds.AddRange(categories.Select(c => c.Id));
                newsWidgetCategory.SetItems(
                    (new[] { Loc.IsGreek ? "Ενεργή κατηγορία μπάρας" : "Active ticker category" })
                        .Concat(categories.Select(c => Loc.IsGreek ? c.NameEl : c.NameEn)),
                    0);
                options.Controls.Add(Row(
                    Loc.IsGreek ? "Κατηγορία πηγών ειδήσεων" : "News source category",
                    newsWidgetCategory, 230));
                options.Controls.Add(Note(
                    Loc.IsGreek
                        ? "Χρησιμοποιεί τις υπάρχουσες κατηγορίες RSS, όπως Ελλάδα και Διεθνή. Δεν εντοπίζει αυτόματα την τοποθεσία σου."
                        : "Uses your existing RSS categories, such as Greece and International. No location or IP detection.",
                    600));
                newsTopicFilter = new FlatToggle
                {
                    RowWidth = 600,
                    Text = Loc.IsGreek ? "Μόνο ειδήσεις από ενεργά θέματα παρακολούθησης" : "Only news matching enabled watchlists"
                };
                options.Controls.Add(newsTopicFilter);
                options.Controls.Add(Note(Loc.IsGreek
                    ? "Χρησιμοποιεί τα θέματα του Κέντρου πληροφοριών. Χωρίς αντιστοιχίες, η λίστα μένει κενή."
                    : "Uses the Intelligence center watchlists. No matches means an empty list.", 600));
            }
            var layout = new FlatComboBox { Width = 260 };
            var offersGallery = WidgetStudio.CanUseGallery(kind);
            var offersMarketCards = WidgetStudio.CanUseMarketCards(kind);
            var offersWeatherCards = WidgetStudio.CanUseWeatherCards(kind);
            layout.SetItems(Loc.IsGreek
                ? (offersGallery ? new[] { "Τίτλοι", "Με πληροφορίες", "Κάρτες / Newsroom Gallery" }
                    : offersMarketCards ? new[] { "Τίτλοι", "Με πληροφορίες", "Οικονομικές κάρτες" }
                    : offersWeatherCards ? new[] { "Τίτλοι", "Με πληροφορίες", "Κάρτες καιρού" }
                    : new[] { "Τίτλοι", "Με πληροφορίες" })
                : (offersGallery ? new[] { "Headlines", "With context", "Newsroom Gallery cards" }
                    : offersMarketCards ? new[] { "Headlines", "With context", "Market cards" }
                    : offersWeatherCards ? new[] { "Headlines", "With context", "Weather cards" }
                    : new[] { "Headlines", "With context" }), 0);
            var count = new FlatNumber();
            count.Configure(3, 30, 1);
            var showSource = new FlatToggle
            {
                RowWidth = 600,
                Text = Loc.IsGreek ? "Εμφάνιση πηγής" : "Show source"
            };
            var showTime = new FlatToggle
            {
                RowWidth = 600,
                Text = kind == "history"
                    ? (Loc.IsGreek ? "Ώρα δημοσίευσης (δεν αφορά ιστορικά γεγονότα)" : "Publication time (not used for historical events)")
                    : (Loc.IsGreek ? "Εμφάνιση ώρας δημοσίευσης" : "Show publication time"),
                Enabled = kind != "history"
            };
            options.Controls.Add(Row(Loc.IsGreek ? "Διάταξη" : "Layout", layout, 230));
            options.Controls.Add(Row(Loc.IsGreek ? "Μέγιστες εγγραφές" : "Maximum rows", count, 230));
            var fontScale = new FlatNumber();
            fontScale.Configure(80, 160, 5);
            options.Controls.Add(Row(Loc.IsGreek ? "Μέγεθος γραμμάτων (%)" : "Text size (%)",
                fontScale, 230));
            widgetFontScale[kind] = fontScale;
            options.Controls.Add(showSource);
            options.Controls.Add(showTime);
            var hostAccent = new FlatToggle
            {
                RowWidth = 600, Enabled = host.HostedByOpsis,
                Text = Loc.IsGreek ? "Χρώμα έμφασης από το Opsis" : "Use Opsis accent for this widget"
            };
            options.Controls.Add(hostAccent);
            widgetAccentOptions[kind] = hostAccent;
            card.Controls.Add(options);
            flow.Controls.Add(card);
            widgetEditors[kind] = (layout, count, showSource, showTime);
        }
        return page;
    }

    private void ApplyWidgetPreset(string name)
    {
        var profiles = WidgetStudioPresets.Create(name);
        foreach (var (kind, controls) in widgetEditors)
        {
            var p = profiles[kind];
            controls.Layout.SelectSilently(p.Layout switch { "context" => 1, "gallery" or "market-cards" or "weather-cards" => 2, _ => 0 });
            controls.Count.SetValueSilently(p.MaxItems);
            if (widgetFontScale.TryGetValue(kind, out var fontScale))
                fontScale.SetValueSilently(p.FontScalePercent);
            controls.Source.Checked = p.ShowSource;
            controls.Time.Checked = p.ShowTime;
            if (kind == "news" && newsWidgetCategory is not null)
                newsWidgetCategory.SelectSilently(0); // apply preset: active category
            if (kind == "news" && newsTopicFilter is not null)
                newsTopicFilter.Checked = p.FollowWatchedTopicsOnly;
            if (widgetAccentOptions.TryGetValue(kind, out var accent))
                accent.Checked = p.AccentMode == "host";
        }
    }

    private void LoadWidgetStudio()
    {
        foreach (var (kind, controls) in widgetEditors)
        {
            var profile = WidgetStudio.Resolve(host.Config.WidgetProfiles, kind);
            controls.Layout.SelectSilently(profile.Layout switch
            {
                "context" => 1,
                "gallery" when WidgetStudio.CanUseGallery(kind) => 2,
                "market-cards" when WidgetStudio.CanUseMarketCards(kind) => 2,
                "weather-cards" when WidgetStudio.CanUseWeatherCards(kind) => 2,
                _ => 0
            });
            controls.Count.SetValueSilently(profile.MaxItems);
            if (widgetFontScale.TryGetValue(kind, out var fontScale))
                fontScale.SetValueSilently(profile.FontScalePercent);
            controls.Source.Checked = profile.ShowSource;
            controls.Time.Checked = profile.ShowTime;
            if (kind == "news" && newsWidgetCategory is not null)
            {
                var index = newsWidgetCategoryIds.FindIndex(id => string.Equals(
                    id, profile.NewsCategoryId, StringComparison.OrdinalIgnoreCase));
                newsWidgetCategory.SelectSilently(index < 0 ? 0 : index);
            }
            if (kind == "news" && newsTopicFilter is not null)
                newsTopicFilter.Checked = profile.FollowWatchedTopicsOnly;
            if (widgetAccentOptions.TryGetValue(kind, out var accent))
                accent.Checked = profile.AccentMode == "host";
        }
    }

    private Dictionary<string, WidgetStudioProfile> ReadWidgetStudio()
    {
        var selected = new Dictionary<string, WidgetStudioProfile>(StringComparer.OrdinalIgnoreCase);
        foreach (var (kind, controls) in widgetEditors)
        {
            selected[kind] = WidgetStudio.Clean(new WidgetStudioProfile
            {
                Layout = controls.Layout.SelectedIndex switch
                {
                    1 => "context",
                    2 when WidgetStudio.CanUseGallery(kind) => "gallery",
                    2 when WidgetStudio.CanUseMarketCards(kind) => "market-cards",
                    2 when WidgetStudio.CanUseWeatherCards(kind) => "weather-cards",
                    _ => "headlines"
                },
                MaxItems = controls.Count.Value,
                FontScalePercent = widgetFontScale.TryGetValue(kind, out var fontScale)
                    ? fontScale.Value : 100,
                ShowSource = controls.Source.Checked,
                ShowTime = controls.Time.Checked,
                AccentMode = widgetAccentOptions.TryGetValue(kind, out var accent) &&
                    accent.Checked ? "host" : "theme",
                FollowWatchedTopicsOnly = kind == "news" && newsTopicFilter?.Checked == true,
                NewsCategoryId = kind == "news" && newsWidgetCategory is not null &&
                    newsWidgetCategory.SelectedIndex >= 0 &&
                    newsWidgetCategory.SelectedIndex < newsWidgetCategoryIds.Count
                    ? newsWidgetCategoryIds[newsWidgetCategory.SelectedIndex] : ""
            });
        }
        return selected;
    }
}
