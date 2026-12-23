using System.Diagnostics;
using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

internal static class WeatherWarningNavigation
{
    private static readonly HttpClient Client = WeatherWarningLinks.CreateClient();
    private static readonly SemaphoreSlim Gate = new(1, 1);

    // Explicit user action only; no background preflight or probing arbitrary news.
    public static async Task OpenAsync(Control owner, NewsItem item)
    {
        if (!Gate.Wait(0)) return;
        try
        {
            var url = await WeatherWarningLinks.ResolveAsync(Client);
            if (owner.IsDisposed || owner.Disposing) return;
            if (url is not null)
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); return; }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { }
            }
            // Preserve the actual locally generated warning if neither map can be opened.
            MessageBox.Show(owner, item.Title + Environment.NewLine + (item.Summary ?? "") +
                Environment.NewLine + Environment.NewLine + Loc.T("net.providerDown", "meteo.gr"),
                Loc.T("pk.severe.weather"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        finally { Gate.Release(); }
    }
}
