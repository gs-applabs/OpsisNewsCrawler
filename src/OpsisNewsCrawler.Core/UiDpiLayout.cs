namespace OpsisNewsCrawler.Core;

/// <summary>Pure DPI coordinate policy for owner-drawn UI and live video popup bounds.</summary>
public static class UiDpiLayout
{
    public static int Pixels(int logicalPx, int dpi) =>
        Math.Max(1, (int)Math.Round(logicalPx * Math.Clamp(dpi, 96, 480) / 96d));

    public static System.Drawing.Rectangle PopupAt(System.Drawing.Rectangle anchor,
        System.Drawing.Rectangle workArea, int dpi, int logicalWidth = 520, int toolbarPx = 44)
    {
        var width = Math.Min(Pixels(logicalWidth, dpi), Math.Max(1, workArea.Width - 16));
        var toolbar = Pixels(toolbarPx, dpi);
        var height = Math.Min(workArea.Height, Math.Max(1, (int)Math.Round(width * 9.0 / 16) + toolbar));
        var x = Math.Clamp(anchor.Right - width - 16, workArea.Left, workArea.Right - width);
        var y = Math.Clamp(anchor.Top - height - 10, workArea.Top, workArea.Bottom - height);
        return new System.Drawing.Rectangle(x, y, width, height);
    }
}


/// <summary>Bounded normal-window geometry for the five existing standalone widgets.
/// No visibility or monitor state is restored automatically; placement is resolved against
/// the current work areas when the user explicitly opens a widget.</summary>
public sealed record WidgetWindowPlacement(int X, int Y, int Width, int Height)
{
    internal const int MinWidth = 260;
    internal const int MinHeight = 200;

    internal bool IsValid => X is >= -100000 and <= 100000 && Y is >= -100000 and <= 100000 &&
        Width is >= MinWidth and <= 16000 && Height is >= MinHeight and <= 16000;

    public static Dictionary<string, WidgetWindowPlacement> CleanAll(IDictionary<string, WidgetWindowPlacement>? raw)
    {
        var result = new Dictionary<string, WidgetWindowPlacement>(StringComparer.OrdinalIgnoreCase);
        if (raw is null) return result;
        foreach (var kind in WidgetStudio.Kinds)
        {
            var item = raw.FirstOrDefault(kv => string.Equals(kv.Key, kind, StringComparison.OrdinalIgnoreCase) &&
                kv.Value is { IsValid: true });
            if (item.Value is not null) result[kind] = item.Value;
        }
        return result;
    }

    public static WidgetWindowPlacement? Capture(System.Drawing.Rectangle bounds)
    {
        var candidate = new WidgetWindowPlacement(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        return candidate.IsValid ? candidate : null;
    }

    /// <summary>The primary monitor's work area is first. Preserve a surviving
    /// monitor by greatest overlap; if none overlaps, center on the primary.
    /// Always fit the complete window into the chosen work area where feasible.</summary>
    public static System.Drawing.Rectangle Resolve(WidgetWindowPlacement? saved,
        IReadOnlyList<System.Drawing.Rectangle> workAreas, System.Drawing.Size defaultSize)
    {
        var areas = workAreas.Where(a => a.Width > 0 && a.Height > 0).ToArray();
        if (areas.Length == 0) return new System.Drawing.Rectangle(0, 0,
            Math.Max(MinWidth, defaultSize.Width), Math.Max(MinHeight, defaultSize.Height));
        var target = areas[0];
        var valid = saved is { IsValid: true };
        var original = valid ? new System.Drawing.Rectangle(saved!.X, saved.Y, saved.Width, saved.Height)
            : System.Drawing.Rectangle.Empty;
        long best = 0;
        if (valid)
            foreach (var area in areas)
            {
                var overlap = System.Drawing.Rectangle.Intersect(area, original);
                long score = (long)overlap.Width * overlap.Height;
                if (score > best) { best = score; target = area; }
            }
        var width = Math.Clamp(valid ? original.Width : defaultSize.Width, Math.Min(MinWidth, target.Width), target.Width);
        var height = Math.Clamp(valid ? original.Height : defaultSize.Height, Math.Min(MinHeight, target.Height), target.Height);
        var x = best > 0 ? Math.Clamp(original.X, target.Left, target.Right - width) : target.Left + (target.Width - width) / 2;
        var y = best > 0 ? Math.Clamp(original.Y, target.Top, target.Bottom - height) : target.Top + (target.Height - height) / 2;
        return new System.Drawing.Rectangle(x, y, width, height);
    }
}
