using OpsisNewsCrawler.Core;
using OpsisNewsCrawler.Windows;

namespace OpsisNewsCrawler.App;

internal static class Program
{
    private const string IntroGateName = @"Local\OpsisNewsCrawler.InstallerIntro";
    private static bool AcquireIntroGate(Mutex gate, TimeSpan wait)
    {
        try { return gate.WaitOne(wait); }
        catch (AbandonedMutexException) { return true; }
    }

    // WinForms, the clipboard, drag and drop and WebView2 (live preview) all need a single-threaded apartment.
    [STAThread]
    private static int Main(string[] args)
    {
        // Only the explicit CI probe reads this timestamp; no production telemetry.
        var startupTimestamp = args.Contains("--resource-soak") ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
        if (args.Length > 0 && args[0] == UpdateHelper.Switch) return UpdateHelper.Run(args[1..]);   // the update helper: no window, no script engine
        // Started by the installer's last page only: plays the family intro and ends. Before any settings, registry or single-instance work.
        if (args.Length > 0 && args[0] == "--installer-intro")
        {
            using var introGate = new Mutex(false, IntroGateName);
            if (!AcquireIntroGate(introGate, TimeSpan.Zero)) return 0;
            try
            {
                if (Mutex.TryOpenExisting("OpsisNewsCrawler.SingleInstance", out var running))
                { running.Dispose(); return 0; }
                ApplicationConfiguration.Initialize();
                Application.Run(new InstallerIntro(args.Length > 1 ? args[1] : "english"));
                return 0;
            }
            finally { introGate.ReleaseMutex(); }
        }
        if (Array.IndexOf(args, "--make-icon") is >= 0 and var iconAt && iconAt + 1 < args.Length)
        {
            // Writes the program icon (Assets\app.ico) from the drawing in AppIconArt; also a strip of animation frames next to it.
            var target = args[iconAt + 1];
            AppIconArt.WriteIcoFile(target);
            using (var sheet = new Bitmap(256 * 4, 256 * 2))
            using (var g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.FromArgb(30, 30, 34));
                for (var i = 0; i < 8; i++)
                {
                    using var frame = AppIconArt.Render(256, i / 8.0);
                    g.DrawImage(frame, (i % 4) * 256, (i / 4) * 256);
                }
                sheet.Save(Path.ChangeExtension(target, ".frames.png"));
            }
            using (var small = new Bitmap(900, 260))
            using (var g2 = Graphics.FromImage(small))
            {
                g2.Clear(Color.FromArgb(32, 32, 36));
                g2.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g2.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                var x = 10;
                foreach (var size in new[] { 16, 24, 32, 48, 64 })
                {
                    using var one = AppIconArt.Render(size, 0.1);
                    g2.DrawImage(one, x, 10, size * 3, size * 3);
                    x += size * 3 + 16;
                }
                small.Save(Path.ChangeExtension(target, ".sizes.png"));
            }
            return 0;
        }

        if (Array.IndexOf(args, "--snapshot") is >= 0 and var at && at + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgAt = Array.IndexOf(args, "--config");
            using var snapHost = new TickerHost(cfgAt >= 0 && cfgAt + 1 < args.Length ? args[cfgAt + 1] : null);
            using var snapForm = new SettingsForm(snapHost);
            snapForm.SaveSnapshots(args[at + 1]);
            return 0;
        }

        if (Array.IndexOf(args, "--snapshot-bar") is >= 0 and var barAt && barAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            BarSnapshot.Save(args[barAt + 1]);
            return 0;
        }

        if (Array.IndexOf(args, "--snapshot-welcome") is >= 0 and var wAt && wAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgW = Array.IndexOf(args, "--config");
            using var wHost = new TickerHost(cfgW >= 0 && cfgW + 1 < args.Length ? args[cfgW + 1] : null);
            SuiteSnapshots.Welcome(args[wAt + 1]);
            return 0;
        }

        if (Array.IndexOf(args, "--snapshot-suite") is >= 0 and var sAt && sAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgS = Array.IndexOf(args, "--config");
            using var sHost = new TickerHost(cfgS >= 0 && cfgS + 1 < args.Length ? args[cfgS + 1] : null);
            SuiteSnapshots.Suite(args[sAt + 1], sHost.DataDirectory);
            return 0;
        }

        if (Array.IndexOf(args, "--snapshot-minimise") is >= 0 and var mAt && mAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgM = Array.IndexOf(args, "--config");
            using var mHost = new TickerHost(cfgM >= 0 && cfgM + 1 < args.Length ? args[cfgM + 1] : null);
            SuiteSnapshots.Minimise(args[mAt + 1]);
            return 0;
        }
        if (Array.IndexOf(args, "--audit-settings") is >= 0 and var auAt && auAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgAu = Array.IndexOf(args, "--config");
            using var auHost = new TickerHost(cfgAu >= 0 && cfgAu + 1 < args.Length ? args[cfgAu + 1] : null);
            return SettingsAudit.Run(auHost, args[auAt + 1]) ? 0 : 1;
        }
        if (Array.IndexOf(args, "--make-brand-art") is >= 0 and var baAt && baAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            BrandArt.SaveAll(args[baAt + 1]);
            return 0;
        }
        if (Array.IndexOf(args, "--snapshot-geo") is >= 0 and var geAt && geAt + 2 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgGe = Array.IndexOf(args, "--config");
            using var geHost = new TickerHost(cfgGe >= 0 && cfgGe + 1 < args.Length ? args[cfgGe + 1] : null);
            GeoSnapshot.Run(geHost, args[geAt + 1], args[geAt + 2]);
            return 0;
        }
        if (Array.IndexOf(args, "--snapshot-live-icon") is >= 0 and var liAt && liAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            LiveIconSnapshot.Save(args[liAt + 1]);
            return 0;
        }

        if (Array.IndexOf(args, "--snapshot-hazard-card") is >= 0 and var hcAt && hcAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var result = HazardCardSnapshot.Save(args[hcAt + 1]);
            File.WriteAllText(args[hcAt + 1] + ".txt", result);
            return 0;
        }

        if (Array.IndexOf(args, "--snapshot-hazard-bar") is >= 0 and var hbAt && hbAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            HazardBarSnapshot.Save(args[hbAt + 1]);
            return 0;
        }

        if (Array.IndexOf(args, "--snapshot-hazard-icons") is >= 0 and var hiAt && hiAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            HazardIconSheet.Save(args[hiAt + 1]);
            return 0;
        }

        if (Array.IndexOf(args, "--snapshot-tall") is >= 0 and var taAt && taAt + 2 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgTa = Array.IndexOf(args, "--config");
            using var taHost = new TickerHost(cfgTa >= 0 && cfgTa + 1 < args.Length ? args[cfgTa + 1] : null);
            TallSnapshot.Run(taHost, args[taAt + 1], int.Parse(args[taAt + 2]), taAt + 3 < args.Length && int.TryParse(args[taAt + 3], out var tallHeight) ? tallHeight : 2200);
            return 0;
        }
        if (Array.IndexOf(args, "--audit-scroll") is >= 0 and var scAt && scAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgSc = Array.IndexOf(args, "--config");
            using var scHost = new TickerHost(cfgSc >= 0 && cfgSc + 1 < args.Length ? args[cfgSc + 1] : null);
            return ScrollAudit.Run(scHost, args[scAt + 1]) ? 0 : 1;
        }
        if (Array.IndexOf(args, "--audit-layout") is >= 0 and var lyAt && lyAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgLy = Array.IndexOf(args, "--config");
            using var lyHost = new TickerHost(cfgLy >= 0 && cfgLy + 1 < args.Length ? args[cfgLy + 1] : null);
            return LayoutAudit.Run(lyHost, args[lyAt + 1]) ? 0 : 1;
        }
        if (Array.IndexOf(args, "--snapshot-portfolio") is >= 0 and var pfAt && pfAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgPf = Array.IndexOf(args, "--config");
            using var pfHost = new TickerHost(cfgPf >= 0 && cfgPf + 1 < args.Length ? args[cfgPf + 1] : null);
            pfHost.SnapshotPortfolio(args[pfAt + 1], 14);
            return 0;
        }

        // --snapshot-analytics <folder> [--config f]: every view of the Analytics window as PNG, with made-up headlines (a visual check).
        if (Array.IndexOf(args, "--snapshot-analytics") is >= 0 and var axAt && axAt + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgAx = Array.IndexOf(args, "--config");
            using var axHost = new TickerHost(cfgAx >= 0 && cfgAx + 1 < args.Length ? args[cfgAx + 1] : null);
            axHost.SnapshotAnalytics(args[axAt + 1]);
            return 0;
        }

        if (Array.IndexOf(args, "--snapshot-analysis") is >= 0 and var anAt && anAt + 2 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfgAn = Array.IndexOf(args, "--config");
            using var anHost = new TickerHost(cfgAn >= 0 && cfgAn + 1 < args.Length ? args[cfgAn + 1] : null);
            anHost.SnapshotAnalysis(args[anAt + 1], int.Parse(args[anAt + 2]), 10);
            return 0;
        }

        // A probe (own --config, snapshot, audit, test switch) never touches the real registry (start-up entry, uninstall entries).
        WinRegistry.Configure(args);

        // Only one ticker at a time.
        // A run with its own --config (tests, a second profile) does not collide with the normal instance.
        var configArgAt = Array.IndexOf(args, "--config");
        var mutexName = configArgAt >= 0 && configArgAt + 1 < args.Length
            ? "OpsisNewsCrawler.SingleInstance." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(args[configArgAt + 1]).ToLowerInvariant())))[..16]
            : "OpsisNewsCrawler.SingleInstance";
        // Serialize the default launch with setup playback; separate diagnostic profiles stay independent.
        using var introGateForStartup = new Mutex(false, IntroGateName);
        bool introGateHeld = configArgAt < 0 && AcquireIntroGate(introGateForStartup, TimeSpan.FromSeconds(30));
        if (configArgAt < 0 && !introGateHeld) return 1;
        Mutex singleInstance;
        bool createdNew;
        try { singleInstance = new Mutex(true, mutexName, out createdNew); }
        finally { if (introGateHeld) introGateForStartup.ReleaseMutex(); }
        using var instanceLease = singleInstance;
        if (!createdNew)
        {
            // The default instance may be the plugin inside Opsis or an earlier start: say so instead of doing nothing.
            if (configArgAt < 0 && !Environment.GetCommandLineArgs().Skip(1).Any(a => a.StartsWith("--", StringComparison.Ordinal)))
            {
                ApplicationConfiguration.Initialize();
                MessageBox.Show(Loc.T("app.alreadyRunning"), Loc.T("app.name"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return 0;
        }

        ApplicationConfiguration.Initialize();

        // Publish the PID-scoped shutdown event before host initialization, which
        // can take longer on a cold machine even when the bars stay hidden.
        // If a nested startup message pump delivers the request before the tray
        // and host are ready, defer normal teardown until initialization finishes.
        Action? shutdownWhenReady = null;
        bool shutdownPending = false;
        using var shutdownListener = InstallerShutdownListener.TryCreate(
            SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext(), () =>
            {
                if (shutdownWhenReady is { } close) close();
                else shutdownPending = true;
            });

        var configAt = Array.IndexOf(args, "--config");
        using var host = new TickerHost(configAt >= 0 && configAt + 1 < args.Length ? args[configAt + 1] : null,
            null, false, false, configAt < 0 ? InstallChecks.ApplyStartupHandoff : null);
        var settings = new Lazy<SettingsForm>(() => new SettingsForm(host));
        using var context = new ApplicationContext();
        host.Window.FormClosed += (_, _) => context.ExitThread();
        var exiting = false;

        using var tray = new NotifyIcon
        {
            Icon = AppIcon.Get(),
            Visible = true,
            Text = "Opsis News Crawler"
        };

        // The icon of the notification area is STILL (it never moves). It shows the live state: the weather symbol and the highest alert; the picture is drawn again
        // when that state changes (checked on the UI thread by a slow timer) and the tooltip says it in words.
        var staticIcon = AppIcon.Get();
        var liveDirty = 1;
        LiveIconState.Changed += () => Interlocked.Exchange(ref liveDirty, 1);
        Icon? liveTrayIcon = null;
        using var trayTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        trayTimer.Tick += (_, _) =>
        {
            if (Interlocked.Exchange(ref liveDirty, 0) != 1) return;
            using var bitmap = AppIconArt.Render(Math.Max(16, SystemInformation.SmallIconSize.Width), 0);
            var next = AppIconArt.ToIcon(bitmap);
            var previous = liveTrayIcon;
            tray.Icon = next;
            liveTrayIcon = next;
            previous?.Dispose();
            var tip = LiveIconState.Tip;
            tray.Text = tip.Length == 0 ? "Opsis News Crawler" : ("Opsis News Crawler\n" + tip).Substring(0, Math.Min(("Opsis News Crawler\n" + tip).Length, 127));
        };
        trayTimer.Start();

        var menu = new ContextMenuStrip();
        var menuBars = new ToolStripMenuItem(Loc.T("chk.barsEnabled")) { Checked = host.Config.BarsEnabled };
        menuBars.Click += (_, _) => host.SetBarsEnabled(!host.Config.BarsEnabled);
        host.BarsEnabledChanged += () => menuBars.Checked = host.Config.BarsEnabled;
        menu.Items.Add(menuBars);
        var snoozeMenu = new ToolStripMenuItem(Loc.T("pk.snooze.bars"));
        var snooze15 = new ToolStripMenuItem(Loc.T("pk.for.15.minutes"));
        var snooze60 = new ToolStripMenuItem(Loc.T("pk.for.60.minutes"));
        var cancelSnooze = new ToolStripMenuItem(Loc.T("pk.cancel.snooze")) { Enabled = false };
        snooze15.Click += (_, _) => host.SnoozeBars(TimeSpan.FromMinutes(15));
        snooze60.Click += (_, _) => host.SnoozeBars(TimeSpan.FromMinutes(60));
        cancelSnooze.Click += (_, _) => host.CancelSnooze();
        snoozeMenu.DropDownItems.AddRange(new ToolStripItem[] { snooze15, snooze60, cancelSnooze });
        host.SnoozeChanged += active => cancelSnooze.Enabled = active;
        menu.Items.Add(snoozeMenu);
        var menuPortfolio = menu.Items.Add(Loc.T("tray.portfolio"), null, (_, _) => host.ShowPortfolio());
        var menuAnalysis = menu.Items.Add(Loc.T("tray.analysis"), null, (_, _) => host.ShowAnalysis());
        var widgetMenu = new ToolStripMenuItem(Loc.T("nav.widgetStudio"));
        foreach (var kind in WidgetStudio.Kinds)
        {
            var item = new ToolStripMenuItem(WidgetStudio.Title(kind)) { Tag = kind };
            item.Click += (_, _) => host.ShowStandaloneWidget(kind);
            widgetMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(widgetMenu);
        var menuSettings = menu.Items.Add(Loc.T("tray.settings"), null, (_, _) => settings.Value.ShowSettings());
        var menuRefresh = menu.Items.Add(Loc.T("tray.refresh"), null, (_, _) => host.Refresh());
        var menuWelcome = menu.Items.Add(Loc.T("tray.welcome"), null, (_, _) => host.ShowWelcome());
        var menuSuite = menu.Items.Add(Loc.T("tray.suite"), null, (_, _) => host.ShowSuite());
        // One item that switches between Pause and Resume.
        var menuPause = menu.Items.Add(Loc.T("tray.pause"), null, (_, _) => { if (host.Paused) host.Resume(); else host.Pause(); });
        void UpdatePauseItem() => menuPause.Text = Loc.T(host.Paused ? "tray.resume" : "tray.pause");
        host.PausedChanged += UpdatePauseItem;
        menu.Items.Add(new ToolStripSeparator());
        void RequestExit()
        {
            if (exiting) return;
            exiting = true;
            try
            {
                if (settings.IsValueCreated) settings.Value.FlushPendingChanges();
            }
            finally
            {
                try { host.Stop(); }
                finally { tray.Visible = false; context.ExitThread(); }
            }
        }
        var menuExit = menu.Items.Add(Loc.T("tray.exit"), null, (_, _) => RequestExit());
        tray.ContextMenuStrip = menu;
        // A new version: one notification per version; a click on it opens settings.
#if OPSIS_NOTIFICATION_CANDIDATE
        var notificationRouter = new Opsis.UI.NotificationRouter();
        using var customNotification = new Opsis.UI.CustomBalloonPresenter();
#endif
        host.UpdateNotificationPresenter = info =>
        {
            if (exiting || !tray.Visible || tray.Icon is null) return false;
#if OPSIS_NOTIFICATION_CANDIDATE
            Opsis.UI.OpsisStrings.Language = Loc.Language;
            var message = new Opsis.UI.NotificationMessage(UpdateAnnouncePolicy.NotificationEventId(info.Version),
                Loc.T("upd.notifyTitle"), Loc.T("upd.notifyBody", info.Version));
            var channel = host.Config.UseCustomUpdateNotification ? Opsis.UI.NotificationChannel.Custom :
                Opsis.UI.NotificationChannel.WindowsBalloon;
            // Keep the existing action: the user enters settings, where the
            // trusted download and explicit confirmation remain authoritative.
            var result = notificationRouter.Present(message, channel,
                m => customNotification.TryShow(m, "OPSIS News Crawler", staticIcon,
                    new[] { new Opsis.UI.NotificationAction(Loc.T("tray.settings"), () => settings.Value.ShowSettings(), true) }),
                m => Opsis.UI.WindowsBalloon.TryShow(tray, m, 10000));
            return result is Opsis.UI.NotificationResult.Accepted or Opsis.UI.NotificationResult.Duplicate;
#else
            tray.BalloonTipTitle = Loc.T("upd.notifyTitle");
            tray.BalloonTipText = Loc.T("upd.notifyBody", info.Version);
            tray.BalloonTipIcon = ToolTipIcon.Info;
            tray.ShowBalloonTip(10000);
            // Accepted by Windows is not proof of on-screen delivery.
            return true;
#endif
        };
        tray.BalloonTipClicked += (_, _) => settings.Value.ShowSettings();
        // After an update setup was handed over, the program ends so the installer can replace its files and open it again.
        host.ExitRequested += RequestExit;
        Loc.Changed += () =>
        {
            menuBars.Text = Loc.T("chk.barsEnabled");
            menuPortfolio.Text = Loc.T("tray.portfolio");
            menuAnalysis.Text = Loc.T("tray.analysis");
            widgetMenu.Text = Loc.T("nav.widgetStudio");
            foreach (ToolStripMenuItem item in widgetMenu.DropDownItems)
                if (item.Tag is string kind) item.Text = WidgetStudio.Title(kind);
            menuSettings.Text = Loc.T("tray.settings");
            menuRefresh.Text = Loc.T("tray.refresh");
            menuWelcome.Text = Loc.T("tray.welcome");
            menuSuite.Text = Loc.T("tray.suite");
            UpdatePauseItem();
            snoozeMenu.Text = Loc.T("pk.snooze.bars");
            snooze15.Text = Loc.T("pk.for.15.minutes");
            snooze60.Text = Loc.T("pk.for.60.minutes");
            cancelSnooze.Text = Loc.T("pk.cancel.snooze");
            menuExit.Text = Loc.T("tray.exit");
        };
        tray.DoubleClick += (_, _) => settings.Value.ShowSettings();

        host.SettingsRequested += () => settings.Value.ShowSettings(); // right-click on the strip

        // A closing splash shrinks into the header icon of the settings window when that is open, otherwise into the tray area.
        host.MinimiseTargetProvider = () =>
        {
            var header = settings.IsValueCreated ? settings.Value.HeaderIconScreenRect() : Rectangle.Empty;
            return header.IsEmpty ? MinimiseTarget.Tray() : header;
        };
        InstallChecks.Run(host);
        host.Start();

        if (args.Contains("--portfolio")) host.ShowPortfolio(); // handy for testing
        if (args.Contains("--welcome")) host.ShowWelcome();     // test switches: the guide / the family window at once
        if (args.Contains("--suite")) host.ShowSuite();
        if (args.Contains("--test-welcome-close"))
        {
            var closer = new System.Windows.Forms.Timer { Interval = 5000 };
            closer.Tick += (_, _) => { closer.Stop(); host.CloseWelcome(); };
            closer.Start();
        }

        // First start of a new major/minor version: the welcome guide, a moment after the bar is up (nothing waits for it).
        if (!args.Contains("--welcome") && host.ShouldShowWelcome())
        {
            var first = new System.Windows.Forms.Timer { Interval = 2500 };
            first.Tick += (_, _) => { first.Stop(); first.Dispose(); host.ShowWelcome(); };
            first.Start();
        }

        if (args.Contains("--test-weather-alert"))
        {
            var tw = new System.Windows.Forms.Timer { Interval = 6000 };
            tw.Tick += (_, _) => { tw.Stop(); host.SimulateWeatherAlert(); };
            tw.Start();
        }

        if (args.Contains("--test-taskbar-hidden"))
        {
            // Behaves as if the auto-hiding taskbar were hidden, to see the desktop bar that stands in for it.
            var th = new System.Windows.Forms.Timer { Interval = 6000 };
            th.Tick += (_, _) => { th.Stop(); host.SimulateTaskbarHidden(true); };
            th.Start();
        }

        if (args.Contains("--test-breaking"))
        {
            // Simulates an urgent headline a few seconds after the start (for testing the red bar and the live button).
            var t = new System.Windows.Forms.Timer { Interval = 6000 };
            t.Tick += (_, _) =>
            {
                t.Stop();
                host.SimulateBreaking("Έκτακτο: δοκιμαστική είδηση για τον έλεγχο της μπάρας");
            };
            t.Start();
        }

        if (host.Config.IsFirstRun && !args.Contains("--settings"))
        {
            // First start ever: show the settings once so the owner can pick language, content and position.
            settings.Value.SelectTab(0);
            settings.Value.ShowSettings();
        }

        if (args.Contains("--settings"))
        {
            var tabArg = Array.IndexOf(args, "--tab");
            if (tabArg >= 0 && tabArg + 1 < args.Length && int.TryParse(args[tabArg + 1], out var tab)) settings.Value.SelectTab(tab);
            settings.Value.ShowSettings(); // handy for testing and shortcuts
        }

        ResourceProbe? probe = null;
        var probeAt = Array.IndexOf(args, "--resource-soak");
        if (probeAt >= 0 && probeAt + 2 < args.Length && configArgAt >= 0 &&
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" &&
            int.TryParse(args[probeAt + 2], out var seconds))
            probe = new ResourceProbe(host, args[probeAt + 1], seconds, startupTimestamp, RequestExit);
        // No MainForm.Show: disabled bars stay hidden. The same normal shutdown
        // path handles requests received before the application message loop.
        shutdownWhenReady = RequestExit;
        try
        {
            if (shutdownPending) RequestExit();
            else Application.Run(context);
        }
        finally
        {
            if (settings.IsValueCreated) settings.Value.FlushPendingChanges();
            host.Stop();
            tray.Visible = false;
            probe?.Dispose();
            if (settings.IsValueCreated) settings.Value.Dispose();
        }
        trayTimer.Stop();
        tray.Icon = staticIcon;
        liveTrayIcon?.Dispose();
        return 0;
    }
}
