## Stable shared UI reconciliation — 27 December 2026
Current R5 owner lane `r5/crawler-owner-20261223` now adopts the exact official stable OPSIS.UI 0.7.0, retaining notification development-mode guards and matching host/calendar fixture refs. Legacy 2.8/0.6.1 references are historical. The existing serial workflow is the only Windows push lane for this owner branch; `[crawler-r5-check]` freezes a candidate. Linux hold and free lawful source policy unchanged.

> **Active R5 authority / mandatory first read (2026-12-21):** [AGENTS.md](AGENTS.md), central [MASTER ROADMAP 5.0](https://github.com/gs-applabs/gs-applabs/blob/main/docs/roadmap/R5.0/MASTER-ROADMAP.md) and [TASKS.json](https://github.com/gs-applabs/gs-applabs/blob/main/docs/roadmap/R5.0/TASKS.json) govern all sessions. The existing journal `CHANGELOG.md` is the local evidence owner, not a second roadmap. Resolve the live active branch `roadmap/r41-5-visual-motion`; older branch/version/status claims below are historical where superseded. Preserve every applicable technical requirement and owner decision. No duplicate progress files.

# Opsis News Crawler — project guide for Claude Code

A Windows desktop news/market ticker bar (.NET 11, WinForms). It runs standalone
(`OpsisNewsCrawler.exe`) and as a plugin hosted by **Opsis / Opsis**.
Owner's language is Greek: reply to the user in Greek unless asked otherwise; code, identifiers and
comments stay in English; UI strings are bilingual "Ελληνικά / English".


## Current .NET 11 + Opsis 2.8 integration rule (2026-11-24)
- Build with .NET 11; Crawler product version 0.31.0, Crawler plugin/contract ABI 1.0.0.0 and Opsis.UI 0.6.1 (assembly 0.1.0.0). The exact certified UI DLL is committed in `libs/` (see `libs/README.md`).
- Host and all plugins must load the **same compiled** shared ABI contract binary. The app, Windows, plugin and tests reference `libs/OpsisNewsCrawler.Plugin.Abstractions.dll` from Opsis 2.8; the source project is a mirror and must never be packaged as a replacement. The plugin installer must reject inconsistent SHA256 for host contract or UI6; it must not silently replace host-owned binaries.
- Current release is 0.31.0 (tag `v0.31.0`); continue from `main` or from a newer unreleased candidate named at the top of CHANGELOG.md. Read the current source ownership/backlog cross-check at the top of CHANGELOG.md before changing code; do not treat historical PR #7/#8 or pre-P2 status as current. Check exact refs, existing service owner and regression coverage. Review the CI source-overlap report before any new implementation; lexical matches require manual review, not automatic deletion. Release gates passed in CI (CHANGELOG 0.30.1); physical-machine acceptance remains open.
- The current canonical development journal is `CHANGELOG.md`; do not create or link new dated progress/handoff files. Keep source documentation (`docs/DATA-SOURCES.md`, `docs/SECURITY.md`, etc.) separate from progress history.

## Mandatory free-source rule (owner correction, 2026-12-01)
- Use only genuinely free data sources with no API key, account, trial, subscription or required payment. A public keyless API is allowed; do not mistake a free account tier for a free source. No credential fields, embedded keys, shared paid accounts or bypass of provider restrictions. Verify public endpoint and permission/limits before integration. Keep unverified coverage explicitly open and preserve local file imports and official source links.

## Mandatory pre-implementation cross-check (owner rule, permanent)
Before EVERY new feature, fix, refactor or Mega Pass:
1. Read the current CHANGELOG ownership ledger, current requirements and exact Git refs. Review actual CI/overlap evidence and do not call historical or staged work released.
2. Locate existing implementation, callers, settings/UI, dependencies, tests and cross-app owner at the exact candidate SHA. Compare requested behavior with actual behavior, not names or old plans alone. Classify as existing / partial / missing / intentional compatibility / unverified.
3. Extend or repair the existing canonical implementation first. Do not introduce a second provider, engine, scheduler, cache, widget, shared control, storage schema or family service for the same responsibility. Preserve settings, ABI and concurrent selected features; use optional demand and release on last consumer. A genuinely different responsibility or necessary standalone fallback must be recorded with rationale, ownership and tests.
4. Review lexical overlap candidates manually; do not delete code based on text similarity alone. Reuse shared services across the Opsis family where supported; keep independent compatibility/migration paths until tested. No silent loss of prior requirements.
5. Record affected requirements, existing owner, reuse decision, actual changes, regression tests and remaining gaps in the canonical CHANGELOG/current audit, before advancing. Preserve unmerged work, avoid canceling active long checks, and use exact-SHA Windows evidence; no percentages or completion claims unsupported by tests.
This applies to all assistants and future sessions, not only the current pass. If evidence is unavailable, state the gap and do not claim a full cross-check.

## Release state (2026-11-28)
The 0.30.1 handoff is complete: PR #18 merged and released; PR #15 and #17 are included in `main`. `release/030-claude-final-gate` and the "Release handoff" section of CHANGELOG.md are history. Open gaps are listed in the 0.30.1 CHANGELOG entry. Keep the permanent pre-implementation cross-check in force.

## READ FIRST
1. `CHANGELOG.md` — canonical historical status and current P0/P1/P2 gates; do not use deleted historical progress files.
2. `docs/USER-REQUIREMENTS-2026-10-13.md` — the owner's latest requirement list, verbatim (Greek).
3. `docs/DATA-SOURCES.md` — which market-data / news sources were verified and which are forbidden.

## Hard facts about the state of the code
- The solution builds with 0 errors/0 warnings on Windows (`dotnet build OpsisNewsCrawler.sln -c Release`) and the installer compiles (`Output\OpsisNewsCrawler-Setup.exe`). Since 2026-10-13 it has been run and checked on a real desktop; historical run claims are archived in `CHANGELOG.md`; new P0 functionality requires current GitHub Actions and real-desktop verification.
- WinForms analyzer **WFO1000** is silenced in the Windows project (`NoWarn`), like in Opsis; `TickerCanvas` still uses `GetX()/SetX()` methods.
- Greek.isl is not shipped with Inno Setup 6.7: the installer uses only `Default.isl` and bilingual custom messages (the only place that still mixes the two languages).

## Build / run
```
Run-OpsisNewsCrawler-Build.bat      menu: 1 build+run, 2 build+installer, 3 both, 4 uninstall
dotnet build OpsisNewsCrawler.sln -c Release
```
The bat publishes the app to `bin\` (framework-dependent), copies the plugin to `bin\plugins\Opsis - Desktop Customization\` (the installer registers that folder under `HKCU\Software\Opsis\PluginPaths`),
and compiles `OpsisNewsCrawler.iss` with Inno Setup 7/6/5 (`ISCC`, found automatically). Output: `Output\OpsisNewsCrawler-Setup.exe`.

## Solution layout (`src/`)
| Project | Role |
|---|---|
| `OpsisNewsCrawler.Core` (net11.0) | models, `TickerState`, `AppConfig` (JSON in `%AppData%\OpsisNewsCrawler\config.json`), RSS parsing, other non-UI logic |
| `OpsisNewsCrawler.Windows` (net11.0-windows) | all WinForms UI + Win32 interop: `TickerHost` (owns window, config, refresh loops), `TickerWindow`, `TickerCanvas` (custom painted strip), `ArticlePreviewForm`, `SettingsForm`, `FaviconCache`, `Native` |
| `OpsisNewsCrawler.App` | standalone exe (tray icon, single instance mutex) |
| `OpsisNewsCrawler.Plugin.Abstractions` | `IOpsisNewsCrawlerPlugin` contract that Opsis implements against |
| `OpsisNewsCrawler.OpsisPlugin` | the plugin DLL; wraps the same `TickerHost` |

Key rule: the ticker **state lives in Core (`TickerState`), never in the UI**, so a host can pause/resume/
reposition/refresh without losing the scroll position.

## Conventions
- UI thread only for `TickerHost`/`TickerWindow`; network work is `async` and marshals back with `Invoke`.
- Network code must never throw into the UI: catch `HttpRequestException`/`TaskCanceledException`/`XmlException`/`IOException`.
- Do not scrape sites whose robots.txt/ToS forbid it (see `docs/DATA-SOURCES.md`). Do not add consent-bypass cookies.
- Do not present delayed data as live. Quotes are labelled delayed.
- Keep the app version in `src/*/*.csproj`, `OpsisNewsCrawler.iss`, and `OpsisNewsCrawlerPlugin.Version` in sync.
- Release assets are prepared in `release\<version>-assets` (ignored by git); the coordinator publishes. Per-release notes live in `docs/releases/`.

## v0.8.0 architecture notes (added 2026-10-13, evening)
- **Single-history policy:** maintain progress/status only in `CHANGELOG.md`. Keep `docs/releases/RELEASE-0.31.0.md` as the current packaging release note, with no separate dated TASKS/HANDOFF progress files. Maintain real tests before calling an item verified.
- **Language**: every UI text goes through `Core/Loc.cs` (`Loc.T("key")`), keys in `Core/Locales/el.json` + `en.json` (embedded; more languages = `locales\<code>.json` next to the exe). Never write mixed "Ελληνικά / English" strings. The locale files are generated: edit the script behind them or edit both JSON files, keep the same keys in both.
- **Drawing**: `TickerCanvas` renders into a 32-bit **alpha** bitmap and copies it with `CompositingMode.SourceCopy`. The window background is a DWM accent backdrop chosen by `Native.SetBackdrop` (state 2 gradient / 3 blur / 4 acrylic). Do NOT use `Form.Opacity` (it blurs the text) and do not use GDI `TextRenderer` on the canvas (alpha 0 = invisible dark text).
- **Bars**: `TickerHost` owns the main bar (`Window`) and an optional second bar inside the taskbar (`SecondWindow`). Each bar shows News, Stocks or Both (split in the middle: `TickerCanvas` x2 in one `TickerWindow`).
- **Quotes** (`Core/Quotes.cs`): Athens delayed files (Euronext), gold-api.com metals, FRED energy. Previous closes are cached in `%AppData%\OpsisNewsCrawler\quotes-cache.json`.
- **Settings UI**: `SettingsPanel` (shared by `SettingsForm` and the Opsis page) built from `FlatControls.cs` (ported from Opsis FlatCheckBox/FlatComboBox/FlatSlider/HoverButton). Colours come only from `Theme`; a host (Opsis) pushes its own with `Theme.SetColors`.
- **Taskbar integration**: free span measured by `TaskbarMetrics` (Win32 child windows + MSAA for the classic task list + UI Automation for the XAML taskbar). The Windows project therefore has `UseWPF=true` and global usings for `System.IO`/`System.Net.Http`.
- **STA**: `App/Program.cs` must keep `[STAThread]` (WebView2 live preview fails with RPC_E_CHANGED_MODE otherwise).
- **Breaking news / live preview**: `Core/Breaking.cs`, `TickerWindow.StartBreaking`, `LivePreviewForm` (WebView2, rectangular, opened only by the user from the pulsing button).
- **Opsis plugin**: contract `Plugin.Abstractions/PluginContract.cs` (copy the built DLL to the Opsis project's `libs\` (that folder is still called `MotionDeskStudio` on disk) when it changes); Opsis side `src/Services/PluginHost.cs`. Hosted: `HostedByOpsis`, `LanguageFollowsHost`, colours pushed by Opsis, about texts shown in Opsis' About page.
- **Test switches**: `OpsisNewsCrawler.exe --settings --tab N`, `--test-breaking`; `Opsis.exe --page plugin:OpsisNewsCrawler`.

## Languages (2026-10-14)
Fourteen UI languages like Opsis: `Core/Locales/<code>.json` (el, en generated by a script; the other twelve are plain JSON, edit them directly, same keys as en.json, missing keys fall back to English). The installer has the same languages (`[Languages]`/`[CustomMessages]` in `OpsisNewsCrawler.iss`, 19 messages each) and passes the choice to the app through `first-run.json`.

## 0.9.0 additions
- Extra bars per monitor: `AppConfig.MonitorBars`, `TickerHost.SyncMonitorWindows`, `TickerWindow.TargetScreen` (bottom of that screen's work area, none of the primary-taskbar logic).
- Read later: `Core/ReadLater.cs`, Ctrl+click in `TickerWindow`, tab "Read later" in `SettingsPanel`.
- RTL: `Loc.IsRtl` (ar/he/fa/ur); `TickerCanvas` mirrors geometry (`ItemRect`, `DrawEntryRtl`), the settings panel sets `RightToLeft`.
- Updates: `Core/UpdateChecker.cs` (GitHub releases API), `Windows/UpdateInstaller.cs` (download + mandatory SHA-256 + start), opt-in `CheckForUpdates`.
- Test aids: `--snapshot <folder> [--config <file>]` (PNG of every settings tab), `--config <file>` for a normal start.

## 0.12.5 additions
- **Release only with `tools\release.ps1`** (publish, mirrors the plugin folder, checks that the plugin DLLs have the app version and that the plugin contract keeps the assembly version of the copy in Opsis\libs, compiles the installer, writes the .sha256). Never bump the `AssemblyVersion` of `Plugin.Abstractions` (frozen 0.8.0.0).
- Icon: `Windows/AppIconArt.cs` (drawn in code; `--make-icon <file>` writes `Assets\app.ico`); animated tray icon in `App/Program.cs`.
- Portfolio: `Core/Portfolio.cs` (positions, `PortfolioCalc`, `EcbRates`, `Technical`), `Windows/PortfolioForm.cs`; the quote service fetches portfolio instruments too (`alsoNeeded`) and keeps 130 daily closes in `QuoteStore`.
- Dependencies: `installer\dependencies.iss` (shared with the Opsis installer) and `Windows/Dependencies.cs`.
- Locales are edited DIRECTLY in `Core/Locales/*.json` now (the old generator script is gone); keep the same keys in all 14 files.
- Test aids: `--snapshot <dir> [--config f]`, `--snapshot-portfolio <png> [--config f]`, `--portfolio`, `--make-icon <ico>`.

## 0.13.0 additions
- **Settings**: `Windows/FlatNav.cs` is the one navigation rail (groups + pages + search + page title); no more rows of pills. All bar settings (placement, what each bar shows, the desktop bar) are on the single Bars page, built with `Combine` and "Title|description" section headings.
- **Market analysis window** (`Windows/AnalysisForm.cs`, `AnalysisCharts.cs`; tray and Sources > Markets flow): candlesticks, back-test, fear & greed, assistant. Logic in `Core/Analysis.cs` (`Backtest`, `FearGreed`), candles in `QuoteStore` (`Candle`, `Candles()`, `RecordCandle()`, file `quotes-cache-ohlc.json`; Athens gives exact OHLC from the trade file, other sources are sampled), `Core/AiAssistant.cs` (Anthropic Messages API with the user's own key; key encrypted with DPAPI in `Windows/SecretStore.cs`, never exported).
- Test aids: `--snapshot-analysis <png> <page 0-3>`; the env variable `OPSISNEWSCRAWLER_DATA` redirects every data folder of the program (settings, log, caches, update files, WebView2 profile); the test projects set it, so tests never touch the real profile.
- Tray: one Pause/Resume item (standalone and in the Opsis plugin menu), Close/Open in the plugin menu.

## 0.17.0 additions
- **Shared controls**: FlatButton / FlatCheckBox / FlatSlider / FlatComboBox / FlatTabs / FlatMenuRenderer / FlatDraw live in the separate repository `..\Opsis.UI`; the Crawler references the committed `libs\Opsis.UI.dll` (named in `libs\Opsis.UI.version.txt`) from App, Windows and OpsisPlugin (every output project needs the Reference, or deps.json misses it). Do not re-add copies here: fix them in Opsis.UI, rebuild, copy the DLL. `Theme` hands tokens to the library only in standalone mode: when hosted by Opsis 2.8, the host owns the process-wide `OpsisTheme` singleton. Never override the host palette. The remaining Flat* controls (FlatNumber, FlatText, FlatList, FlatCard, FlatSwatch, FlatStrip, FlatProgress) stay here for now.


## 0.18.5 additions
- **Settings rows**: yes/no settings are `FlatToggle` (Opsis.UI) built in `SettingsPanel`; `DescribeToggles` adds the one-sentence descriptions, `EnableCardResets`/`ResetCard` give every card with controls a "Reset" link (defaults are found by loading a default `AppConfig` for a moment, `AppConfig.CopyScalars` puts the real plain settings back; nothing is saved until Apply).
- **Quality gate**: `tools/ci-audit.ps1` (also in `.github/workflows/windows-ci.yml`): `--audit-settings` and `--audit-layout` in en/el/de/ar with a throw-away config; both commands return exit code 0/1. Helper controls of forms are listed in `SettingsAudit.UiOnly`.
- **One instance**: `Core/InstanceGuard.cs` (plugin and program share `OpsisNewsCrawler.SingleInstance`), see `docs/COEXISTENCE.md`. Named themes come from `OpsisThemes` in Opsis.UI.
- Test aids: `--snapshot-hazard-icons|-bar|-card <png>`. The update mechanism is written down in `UPDATE-MECHANISM.md` (in the shared notes folder next to the repositories).

## 0.18.6 additions
- **Registry is never touched by probes**: all registry access goes through `IUserRegistry` (`Core/InstallMigration.cs`); `WinRegistry.Configure(args)` (first line of `Main`) isolates every run with `--config`/`--snapshot*`/`--audit*`/`--test*`/`--make*` under `HKCU\Software\OpsisNewsCrawler\IsolatedTest`. Unit tests use `MemoryRegistry`. Never run the installer or uninstaller on the real PC (compile with ISCC only).
- Migration per-user to machine-wide: `OpsisNewsCrawler.iss` (`RemovePerUserInstall`), `Windows/InstallChecks.cs` (checks at start), `UpdateHelperScript` (helper with `-Verb RunAs` + `last-update.log`). Rules for all products: `UPDATE-MIGRATION.md` (in the shared notes folder next to the repositories).

## 0.19.0 additions
- **Performance tiers**: `Core/Performance.cs` (`PerformanceClassifier`, `PerformanceProfile` table, `PerformanceController` with hysteresis), `Windows/HardwareDetector.cs`, applied in `TickerHost.ApplyPerformance` (re-evaluated every minute and on settings changes), setting `AppConfig.PerformanceMode`, test variable `OPSISNEWSCRAWLER_FORCE_TIER`. Details: `docs/PERFORMANCE.md`.
- **Installer end-to-end on free runners**: `.github/workflows/installer-e2e.yml` + `tools/e2e-installer.ps1` (refuses to run outside GitHub Actions / a disposable machine; NEVER run it on a PC in use) + `tools/ci-install-inno.ps1`.

## 0.20.0 additions
- **Urgent news is scored, not keyword-matched**: `Core/BreakingEngine.cs` (stories, confirmation by independent publishers, speed, freshness, source weight, hazard data, negative filters, sensitivity thresholds 72/58/42), `Core/BreakingFeedback.cs` (local "not breaking" / muted source / muted topic, `breaking-feedback.json`), `Core/BreakingWhy.cs` (reason codes to localized sentence, `why.*` keys). `RssNewsProvider` keeps the publishers folded by its near-duplicate removal as `NewsItem.StoryReports`. `AppConfig.BreakingKeywords` = "extra words I care about" (built-in urgent words are in the engine), `BreakingSensitivity`. Details and limits: `docs/BREAKING-NEWS.md`. Tuning rule: change a weight only together with the labelled corpus `tests/.../BreakingCorpus.cs` (precision >= 92 %, recall >= 85 %, Strict no false alarm); the CI step "Urgent-news detector precision and recall" prints the numbers.

## 0.20.2 additions
- **Encoding rule for scripts**: any script that edits a source file names UTF-8 explicitly (Python `open(p, encoding="utf-8")`, PowerShell `-Encoding UTF8`); the default on this PC is cp1253 and silently double-encodes Greek text. `EncodingHygieneTests` scans the whole repository and fails on such text.
