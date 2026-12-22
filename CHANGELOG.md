# Changelog

## Unreleased — R5 owner functional audit 10 (2026-12-22)

- QuoteService matched all instruments by display symbol within provider; distinct Euronext markets/ISINs could receive wrong prices. Partial responses erased absent instruments and older responses could regress price cache.
- Add optional exact source/MIC/code metadata to existing MarketQuote and populate built-in providers; match exact instrument; accept only unambiguous live legacy symbols; keep keyed newest cached observation per wanted instrument for partial failures with explicit UTC warning; exclude fallback from alerts and portfolio snapshot.
- Add two deterministic provider regressions covering same-symbol separate exchanges, partial fallback, regressing and recovering observations, and ambiguous legacy symbols. Prior exact audit09 Windows run 51152576943 PASS: 926 Core + 169 Plugin; new CI pending.
- Legacy cache without instrument identity is deliberately not reused for matching after upgrade until successful refresh. Provider-level cached/live provenance and spot/futures separation still require further audit. No live market-data certification or UI screenshot acceptance.


## Unreleased — R5 owner functional audit 09 (2026-12-22)

- Audit 07 Windows run 51151957153 and installer 51151957181 failed CS1929 in newly authored STA test: AppConfig.Normalize is internal to Core, inaccessible to Plugin.Tests. Audit 08 introduced a second such call.
- Normalize both test fixtures through the real public Save and ReadForImport path instead of inaccessible Core method. No production API visibility change.
- Actual prior failure confirmed from logs 157974596677 and 157974605675; cumulative candidate CI pending.


## Unreleased — R5 owner functional audit 08 (2026-12-22)

- Widget Studio only edits configuration; users cannot see whether the five widgets render without navigating to a separate host catalog. Empty widget state is accessible text only.
- Add opt-in live preview in the existing Widget Studio using exact CrawlerWidgetPanel; explicit desktop placement guidance, no second host or placement engine; release preview on navigation/hidden settings; display visible empty or disabled state.
- Add STA real control creation, demand and navigation disposal regression; no network fixture expected for disabled news feeds; CI pending.
- This is a live settings preview, not standalone persistent desktop placement. Spectrum's actual desktop admission and overlapping-widget enrichment still require host-side acceptance. New strings follow existing Greek/English widget studio fallback; full 14-language translation pending.


## Unreleased — R5 owner functional audit 07 (2026-12-22)

- RSS age filtering after dedup can remove a recent item when an older identical item won; well-formed HTML HTTP 200 can replace cached RSS; parser ignored injected clock; live forecast parser accepted old dated payload.
- Filter age before dedup and prioritize dated over undated; reject non-feed document roots before cache commit; use clock in parsing and source test; validate actual forecast horizon in live service.
- Add scripted HTTP and fixed-clock tests; prior audit 05 Windows PASS, installer cancelled when next candidate pushed; exact CI pending.
- No live provider sweep or network certification in this patch. Valid empty RSS remains accepted; relative Atom links still require review.


## Unreleased — R5 owner functional audit 06 (2026-12-22)

- Hosted tray close called full runtime Stop, removing cached settings and widgets; import copied BarsEnabled before SetBarsEnabled and short-circuited actual window transition; hidden ticker could reopen with obsolete contents; status message created a fresh timer each change.
- Tray hide/show only bars using existing runtime and persistent master switch; preserve explicit host Stop ownership release and safe mode; import through physical bar transition with pending autoapply cleared; refresh content on start; reuse a single disposed status reset timer.
- Add STA import visibility regression and tray captions assertions; exact CI pending.
- No new widget placement engine. Explicit host stop/unload still stops all services. Need actual installed Spectrum compatibility and full physical acceptance.


## Unreleased — R5 owner functional audit 05 (2026-12-22)

- Weather alerts demand required bars even with visible breaking widget; RSS refresh discarded linked weather notices and extended breaking deadline every poll; shared map link polluted read history; closing bars retained breaking state.
- Use existing demand lease for forecast warnings in visible breaking widget; keep active dated forecast snapshot with one-hour expiry using existing minute tick; announce only on enabled bars and preserve checkpoint; separate forecast identities from article links; do not extend breaking deadline for already announced RSS; clear red state when bars stop.
- Prior exact candidate Windows, installer and continuity runs 51129876967/51129876569/51129878246 passed; extend existing STA RuntimeDemandTests with injected forecast results, visible-widget demand, clear, no bar or checkpoint; exact candidate tests pending.
- The test may start a normal asynchronous forecast request, which is cancelled when demand ends; injected result is deterministic. No physical or live-source certification. Plugin separation and overlap enrichment still require acceptance.


## Unreleased — R5 owner functional audit 02 (2026-12-22)

- Consult existing EIA on old successful FRED data, choose newest dated daily observation, guard cache against older observations, sort daily rows, remove cross-instrument percent inference, mark old energy dates and require actual gold/crypto timestamps, block stale commodity urgent alerts.
- Same official FRED/EIA upstream can still be days late; no verified independent real-time free keyless source. Existing Yahoo futures provenance beyond this scoped fix needs review; actual UI/live provider acceptance pending.
- Six freshness/selection assertions and three parameterized stale alert cases authored; exact CI pending.


## Unreleased — R5 owner functional audit 01 (2026-12-22)

- Add whole/left/right destination for main, secondary, desktop and configured monitor bars; keep other half where possible; use News as counterpart when splitting a whole feed; reuse localized position labels; replace obsolete weather link; record Linux hold and proactive full-function audit.
- Disabled bars still require enabling through normal settings; public hazard page is not an individual official bulletin. Widgets, plugin separation, provider freshness and full runtime audit remain open.
- Nine assertions in placement regression; exact CI pending.


## Unreleased — R4.1 R7 recovered source and playback integration (2026-12-21)

- Previous exact Crawler candidate 253556e6feb670996baabcfc9bda7af86c8bc387: Windows run 50751749033 succeeded; installer run 50751749229 all 11 jobs succeeded, including setup build, wizard screenshots, seven Windows 2022 and one Windows 2025 matrix scenarios, actual integrated host with two starts. This is the prior code and legacy intro; no R7 installation evidence.
- Owner archive SHA-256 31c3439cf6040eadb147818cd1600f61294ccc3db6f9ec366f18e3919b5fbd99. Local ZIP/20 hashes pass; ffprobe ten exact 1080p 30 fps clips of 450 frames with H.264/AAC. Actual Crawler/Spectrum frame samples inspected. Canonical full manifest in Spectrum commit 67fd5a878887cbc9b7998842d1bfaa8a027f9fe6. Archive retained in Library; binary transfer is not yet possible through current GitHub connector, no claim assets committed.
- Existing setup-only player now recognizes exact Crawler R7 pair intro-r7.mp4/poster-r7.png (runtime and build SHA-256 checks); keep legacy WebM path distinct until bytes present. RequireR7Intro=true rejects absent assets. Reuse existing volume/skip design from Spectrum, add localized volume, Space skip, native fallback and safe asynchronous close. No new player, external source, timer or SDK ABI. Existing install choice and silent behavior preserved. Windows R7 playback and actual binary inclusion remain pending.

## Unreleased — R4.1 Session 03B, exact Spectrum installer gate (2026-12-21)

- Previous exact Crawler candidate a4e73a049dde76a2a6e0682ec782f3abaf1a7410: Windows run 50748635251 succeeded with 915 Core + 167 Plugin tests, zero warnings/errors and zero lexical overlap groups.
- Extend the existing installer-e2e branch trigger to the current R4.1 candidate; retain existing scenario matrix and installed-runtime smoke. Pin actual Spectrum 5fcad8c1e2507a5609aaa12f776b7c1014e09bf7 (3.6.0.3800, branding candidate) and keep Chronikologio 0584db85ec8bac5d5269202dcabb6417adc8524e. Read the actual shared library blobs in all three repositories: UI 0a6bd61c1fa6e2de861643114b25643219552b00, contract 7beb06349daef31ae4c80f2a47a32c7477f1e50d. No binary substitution or release.
- Reuse the read-only verify-opsis-host-p0 script in the actual installed-host job. Current default pins Spectrum file version and exact public UI SHA-256, with explicit Legacy28 switch for historical 2.8/0.6.1 checks; check both calendar DLLs when requested. Preserve normal installation path and two-start runtime smoke. The older 2.8 workflow is historical and not used as current evidence.
- R7 search: current Crawler tracked intro is the earlier per-app asset, Spectrum tools/intro/r5 exists and variants manifest is V2-Footer-R4. No verified R7 Crawler asset identified here; do not overwrite existing video or claim R7. Exact installer/host run, SDK2 lifecycle and real graphical acceptance pending.

## Unreleased — R4.1 Session 03A, updater and market request discipline (2026-12-21)

- Previous exact candidate a0f96fee652682b1612c5bc0e0cb8edac714a68b: Windows run 50747672567 passed 912 Core + 166 Plugin, zero warnings/errors, UI hash and recovery/layout gates, zero whole-file duplicates and repeated 12-line windows. Screenshots skipped.
- Existing UpdateChecker validates metadata before caching its ETag; invalid responses cannot poison later conditional checks. Cancellation does not commit the metadata cache. Existing UpdateHelper rejects overlapping source/target paths before deletion/copy and skips reparse entries. No new updater, elevation path, release or change to host-owned plugin updates.
- Existing optional Yahoo quote adapter reserves its existing per-symbol cache before the request, retaining last quote on unsuccessful fetch; concurrent attempts and failures respect the 15-minute minimum. Refusal and opt-in checks stay in place, no new provider, credentials, traffic or scheduler; search/history remain their existing distinct responsibilities. This does not certify third-party permission or live coverage.
- Four regression tests: metadata cache, two request reservation tests, and overlapping helper path. No network request in these regressions. Exact candidate CI, actual updater installation and security acceptance pending; R7 asset provenance and SDK2 host lifecycle remain separate gates.

- R4.1 Session 02D settings follow-up: previous exact 02C Windows run 50746833333 succeeded (912 Core + 160 Plugin; zero warnings/errors and zero overlap groups). Standalone settings opacity honors OS High Contrast on construction, apply, preview and system-color change; saved preference stays intact. Existing preview paints opaque system-color strip when High Contrast is active. Existing settings row labels supply accessible names and literal ampersands; sliders/swatches use existing localized labels. Four opacity policy cases added. No hosted window opacity changes, no new theme engine. Actual screenshots and latest CI pending.

## Unreleased — R4.1 Session 02D, calendar evidence and portfolio selection (2026-12-21)

- Existing P2 intelligence center shows selected record in a scrollable read-only details box, including actual/forecast/previous, source unit, reference period and revision only when supplied. Calendar selection restored by event ID on refresh, other views by exact row tuple; selection-bound actions disabled without a matching record. Existing column fitting shares AnalyticsForm's pure width policy and honors manual width changes.
- Existing portfolio table tags rows with their actual position objects; edit/remove/migrate resolve the current list by object identity instead of stale indexes. Preserve selection by identity across price refresh, freeze symbol, show reported quote time/delay in tooltip, ask before removing, restore local changes if save fails. Transaction fields have accessible labels. No new ledger, prices, requests or scheduler.
- Add two regression tests, extend existing calendar STA smoke test. Real screenshots, all language translations of existing Greek/English surfaces and exact candidate CI pending. No main merge or release.

- R4.1 Session 02C follow-up: match WebView navigation completion by its exact navigation ID; old completions cannot enable controls after channel selection. High Contrast cancels/skips the breaking intro and paints a static system-color live button, preserving opaque fill and text. Existing normal motion remains unchanged. Runtime/physical visual acceptance pending.

## Unreleased — R4.1 Session 02C, ticker contrast and live controls (2026-12-21)

- Exact previous commit 0a587f8b6f53affaa5a72c368b4eda217a9e0f0f: Windows run 50742363201 succeeded, 912 Core + 152 Plugin tests, 0 errors/warnings, zero exact duplicate C# groups and zero repeated 12-line windows. Layout audit passed; screenshot capture skipped.
- Existing ticker and preview now share GalleryColorContrast for custom tint foreground instead of different brightness thresholds. Ticker uses an opaque system-color fill in Windows High Contrast, clears DWM backdrop and restores the configured material on exit. This is a fallback, not a measured native Glass rendering certification; actual translucent contrast can still vary by wallpaper.
- Existing LivePreviewForm uses its real 72px toolbar in popup sizing, shared map restore bounds, shared theme repaint, and owned fonts disposed after child controls. Disable play/pause during navigation and concurrent script operations; discard results from old channel generations and recognize exact playback states. Top-level HTML video only; no promise of control of third-party embedded players. No change to network allowlists, permission/download denials or provider ownership.
- Eight additional regression cases for playback state and tint contrast. Exact new CI, real screenshots, high contrast transition and physical multi-monitor video tests pending. No new release or main merge.

- R4.1 Session 02B corrective follow-up: Windows run 50742016088 failed compilation (CS0111, duplicate AnalyticsForm.FitColumns). Integrate the responsive implementation into the pre-existing FitColumns owner, retain the original 45/55 column ratio and verify exactly one declaration by source inspection. No duplicate method or new owner; corrected build pending.

## Unreleased — R4.1 Session 02B, reader and map controls (2026-12-21)

- Existing FocusReader now exposes previous, next and open buttons through the shared UI; disabled at boundaries or without an allowed destination, preserves existing keyboard shortcuts and 1500-character feed-summary bound. Existing STA regression extended for disabled states. Captions follow its existing Greek/English presentation; full 14-language translation and rendered verification remain open.
- Shared MapDetailForm clamps initial/restored window bounds to available working area, including negative-coordinate monitors and small screens; title ellipsis and accessible maximize/restore/close labels. Three geometry cases added. No changes to WebView navigation or resource allowlists, external-link policy, or map providers.
- Simplify existing FlatNav key matching syntax. Exact candidate CI and actual screenshots pending. No new renderer, timer, service or release.

## Unreleased — R4.1 Session 02, analysis surfaces (2026-12-21)

- Previous exact commit d229d3749cb47b417678608ecc77cab6bddfe990: Windows run 50739585033 passed 912 Core + 133 Plugin tests; no build errors, one pre-existing xUnit2031 warning; source-overlap log again zero whole-file duplicates and zero repeated 12-line windows. Actual screenshot steps skipped.
- Existing CandleChart now restricts hover to its price plot, clears stale selections on range change, and constrains tooltip width. Existing LineChart draws separate finite runs, never bridges missing/nonfinite values. Existing FearGreedGauge rejects invalid scores instead of painting a fabricated or nonfinite needle.
- Existing AnalyticsForm proportions both result columns to available width, retaining manual resizing; FlatNav updates selected-page accessibility description, lays out newly added pages, clears stale mouse hover and supports Ctrl+Home/End in the existing search navigation. No new UI engine, data source, timer or dependency.
- Added 16 regression cases; corrected the xUnit2031 assertion without changing test intent. Exact new CI and real screenshots pending; no full visual or release certification.

- R4.1 Session 01B follow-up: measure newly created widget cards after they inherit the gallery font; keep subsequent resize measurement on the same inherited font. Exact candidate CI pending.

## Unreleased — R4.1 Session 01B, adaptive widget cards (2026-12-21)

- Base `067a30dfc32ff17e9d02dccd54916d25e3befd1a`: Windows run 50738750123 passed 912 Core + 125 Plugin tests, 0 build errors and 1 warning, exact shared UI hash, rollback, four-language layout audit; screenshot steps skipped. Actual hygiene log: 300 tracked C# files, zero whole-file duplicate groups and zero repeated 12-significant-line windows. No semantic completeness inferred.
- Existing CrawlerWidgetPanel gallery and GalleryColorContrast remain the owners. Remove the hard 180px minimum card width that can exceed the viewport; calculate available width with existing padding and scrollbar reserve. Measure wrapped text using the actual card font, preserving the existing DPI/font-scaled minimum height. Label and button text preserve literal ampersands; buttons get native ellipsis as fallback. Batch resize operations to prevent recursive layout. No extra renderer, timer, service or dependency.
- Add eight geometry regressions. Real installed widget screenshots, mixed DPI, RTL and keyboard validation remain pending; no claim that text layout is fully certified. No main merge or release.

## Unreleased — R4.1 Session 01, shared UI and gallery parity (2026-12-21)

- Ancestry comparison against `2f6ec6f778dcd09d4c78035ec5162220118a6df1`: 76/76 other non-archive named refs returned zero incoming commits; three archive/* refs excluded, candidate itself not counted. This is Git history coverage, not semantic feature verification. Existing Spectrum host and Crawler candidate record the same 0.7.0 SHA-256; no replacement DLL or parallel theme engine. Update stale binary documentation and enforce the same byte pin in the existing Windows gate, without weakening ABI or release checks.
- Reuse the canonical CrawlerWidgetPanel gallery and existing bounded accessibility text. Compare structural card identity (display text, destination, accessible name/description) instead of concatenated strings. This avoids delimiter collisions and stale screen-reader text when a corrected summary has the same clipped visual representation. No extra timers, providers, controls or data stores. Add regression for identity equality and changed screen-reader text/destination.
- New exact Windows checks and actual screenshots pending. Prior overlap report not independently re-reviewed; no full semantic or installed-host certification and no release.

## Unreleased — R4.1/5 visual motion resilience (2026-12-21)

- Base: integration/r41-unified at `e0769c937a883d2fa8c289c6749f4a573b75c2a8`. Reuse the canonical Core ScrollStepper called by TickerWindow.ScrollTicker and its pause/resume paths; no second animation engine, timer, service or UI dependency.
- Reject nonfinite clock samples and re-establish a baseline without an oversized scroll jump. Add regression cases for NaN and both infinities, including invalid restart and recovery. No provider, ABI, settings or release version changes.
- Exact Windows tests and visual motion acceptance pending; source-overlap artifact not independently reviewed here. This is defensive code, not a measured improvement to normal Stopwatch operation. No release or merge to main.

## 0.31.0 — 2026-12-05: release of the post-0.30.1 line (Pass 24-61)

- Owner decisions: release now, with the certified Opsis.UI 0.6.1 (`libs/`, commits `3a621ce` and `c1a8852`). Consequence, accepted: plugin mode needs an OPSIS with the same UI bytes; published OPSIS 2.8.0.2511 ships 0.6.0, so those users stay on 0.30.1.
- Release blocker found and fixed: the installer still required UI file version 0.6.0.0 while shipping 0.6.1, so integrated installation could never succeed. The `integrated` installer scenario, not run since 0.28.0, is part of installer E2E again. Host verification script and host smoke updated to 0.6.1.
- Product version 0.31.0; plugin and contract ABI stay 1.0.0.0. In-app History, README and `docs/releases/RELEASE-0.31.0.md` updated.
- Gates on the release commit `215c11a3c22d8673aec4799549d0e254a0c62546` (PR #54): Windows build and tests 47572812312 (PR) and 47572808732 (push), 827 Core + 112 Plugin = 939 tests without failures; plugin DLL ABI 47572812334; installer E2E 47572812418, ten jobs including the restored `integrated` scenario; economic calendar live acceptance 47572812472; 30-minute all-tier soak 47572819231 (Low / Balanced / High: private memory change +4.08 / -1.70 / +6.08 MiB, early-to-late median +2.15 / -8.39 / +9.31 MiB, peak private 57.34 / 123.93 / 65.15 MiB, GDI change 0 in all three, each followed by a passing idle demand guard).
- Security 47572842650 (test-only branch commit `09f2565`, source checked out as the exact release commit): Defender signatures 1.463.622.0 found no threats in the rebuilt setup and portable zip, trace scan clean, gitleaks 480 commits without leaks, six projects without known vulnerable packages. Real OPSIS host with the released Opsis.UI 0.6.1 (SHA-256 `73348D684F16F508402CD488F56E71F5779A9E33E325A2518B7924D647231095`): Opsis.UI-public run 47572885741 on branch `gate/crawler-0.31.0-host`, host `d8e8536c1b14c836396d9dec8f0ba853076fcdab`, this Crawler commit and Chronikologio `e4b25db1369765a238bf2fd24a4556c52559ecb4`: 112 + 95 + 373 tests passed, both plugins loaded (`plugins=2`, ABI 1.0.0.0, Crawler 0.31.0, feed san-simera).
- Not verified: physical Windows 10/11, multiple screens/DPI, GPU, UAC/SmartScreen, installed-host lifecycle, multi-hour run, Authenticode. A 30-minute hosted-runner soak does not exclude a slow leak.

## Unreleased — post-0.30.1 Pass 61 (2026-12-04) — candidate; physical acceptance and release decision open

- Base: Pass 60 branch head `6aa0c1659e0622bf4c85e09dfdf0369470933127` (PR #53, unmerged). Its automatic checks passed: Windows build and tests 47249948377 (PR) and 47249946837 (push), plugin DLL ABI 47249948492, installer E2E 47249948727, resource soak 47249948360, economic calendar live acceptance 47249948457.
- A12 fix (existing `EconomicCalendar` iCalendar parser only): `SEQUENCE` was ignored. The last copy of a UID in a file won even when it was an older revision, and a cancellation removed the event even when a newer revision had re-published it. The highest revision per UID now decides, in either file order; at the same revision a cancellation still wins and, without cancellation, the last copy still wins. A missing or invalid `SEQUENCE` counts as 0, so files without it behave as before. Regression test `CalendarRevisionNumberDecidesBetweenCopiesInEitherOrder` (both orders); the calendar subset passed locally (21/21).
- A12, second step (same `EconomicCalendar` and the existing event schema): the optional `Sequence` of a saved event is the revision its source stated. A later download or import that states an older revision no longer replaces or cancels it; JSON and ICS export keep the number. A copy or cancellation without a number applies as before, and old saved files load unchanged. Regression test `CalendarStoredRevisionSurvivesAnOlderLaterDownload`; calendar subset 22/22 locally.
- A12 still open: a cancelled event leaves no tombstone, so an older confirmed copy imported afterwards can add it again; a downgrade to an earlier build drops the stored number; provider-specific identity and corporate coverage are unchanged.
- A21: the in-app History text mentions the optional installer introduction and the revision rule in all 14 languages.
- Pass 61 first commit `5804cfb27a06a9f37c1d3b7a5db21ef137912a09` passed its automatic checks: Windows 47251875786 (PR) and 47251858784 (push), plugin DLL ABI 47251875789, installer E2E 47251876100, resource soak 47251875883, calendar live acceptance 47251875818. Checks of the later commits are read separately.
- A04 evidence: the owner chose to publish a clean copy of the shared UI (public gs-applabs/Opsis.UI-public, PR 1, commit `461de4f`; the original repository stays private). Run 47250066449 passed: the library tests, then one Opsis.UI 0.6.1 DLL (assembly 0.1.0.0) in the host `961720bcbd671d611f1023075d404abee517aeb1`, News Crawler `75a427ffea14a9dc15b7a9ebb1f27ad25c176aa6` and Chronikologio `1a2ef201e7fc2748e56379aa62973f3743c3bf96`, with both plugins loaded by that host. Those pins are older than this candidate. This repository still ships Opsis.UI 0.6.0; adoption of 0.6.1 needs the owner's decision.
- A25: private Opsis.UI jobs still do not start (billing setting); the public copy does not change that. In the public copy, push and pull request events have not started runs so far; its runs were started manually.
- Cross-check: no new provider, engine, timer, store, schema, service or ABI/UI change.

## Unreleased — post-0.30.1 Pass 60 (2026-12-03) — CI gates passed on the code candidate; physical acceptance and release decision open

- Base: exact Pass 59 `0b41f4f38ad7a68bec5f5e69cc27a38137af9a98` (PR #52, no newer commits there; main 032d09fe05c8c321b8016966a62fbff0234bc33a already reconciled). Recorded Pass 59 results: Windows 47088365352 and 47088351527 (818 Core + 112 Plugin = 930, zero warnings/errors; 278 tracked C# files, zero exact duplicate groups, zero repeated 12-line windows), ABI 47088365165, installer E2E 47088365108 (9/9), short Low soak 47088365274, security 47088437120 (workflow source 8376a41c7f63f75b012ca51566a4c85f3fc3c25b; fresh Defender, 471 commits without leaks, six projects without known vulnerable packages; rebuilt assets not proven bit-identical), source-built OPSIS 3.0.0.3600 host and Media Suite 47088446269. Live 47088365177 FAILED 4/8: three Athens RSS (`UnsupportedEndpointBlocked`) and the Eurostat schedule (transport reset before body). Pass 57 long soak 47084294397 is not a Pass 59/60 certification.
- A02 root cause and fix (existing RedirectGuardHandler only): the Windows system proxy object answers "no proxy for this address" with null (or the address itself) while its `IsBypassed` is always false; the Pass 58 classifier treated that as an unsupported proxy and refused every public request through this handler (feeds, feed discovery, favicons, article images) on machines without any proxy. Reproduced without network traffic to the target on a Windows 11 machine with direct access (`HttpWindowsProxy`, GetProxy null): refused before, `DirectOrLocal` after. Direct requests still go through the checked-address connect callback, which refuses a proxy endpoint for public destinations. Configured, authenticated, SOCKS/HTTPS and public-HTTP proxy policies are unchanged. Four regression cases. Not in the published 0.30.1.
- Test isolation: Plugin tests created hosts that could read the signed-in user's `%LocalAppData%\Opsis\feeds\san-simera.json` and register a second feed (HistoryPageTests failed intermittently on a machine with Chronikologio). The existing `OPSIS_FEEDS_DIR` override is now set to a temporary folder for the whole desktop test assembly.
- Owner request (2026-11-29), previously local only: optional "Play the OPSIS introduction" step on the last installer page of the separate install (14 languages, can be unticked, never silent), `--installer-intro <language>`; Skip/Esc/mute, still picture with reduced motion, closes after 22 s at most or at once without WebView2/files. Player reused from Opsis `25f90e7`. Video is the owner-supplied News Crawler edition `Spectrum-V2-Footer-R5-crawler.webm` (WebM, SHA-256 `27c62ec4ccab1b16fed3e3c045e602c5c3fcaaa5cf730b4b689d12f085128abe`, test-checked), captions baked in Greek for every language; the still is its own 14.4 s frame as WebP. Adds about 4.8 MB to setup and portable. Not verified: playback from a real setup, full-length review, RTL, machine without WebView2.
- A25/A04 cause now known: private Opsis.UI jobs do not start (check annotation of job 144205043150, run 47092564067: "recent account payments have failed or your spending limit needs to be increased"). This is an account billing setting for the owner, not a source failure; UI 0.6.1 stays unadopted.
- Cross-check: no new provider, engine, timer, store, service or ABI/UI change; XOOMAR not merged. Local: build 0 warnings/errors; only the network, installer and hygiene subsets of the Core tests were run on the owner's machine, the full suite runs on CI. Open, unchanged: Eurostat schedule live reset (to be re-observed), A01 original wording of GIGA 18–60 and ten host proposals, A05 SDK2/IPC, A06–A08 physical/interactive acceptance, A09 signing, A10–A12 provider rights, A13–A21 reviews, longer/physical soak (the 30-minute all-tier run is recorded below), release decision. In-app Help/History do not yet mention the installer introduction.
- Results for the code candidate `3a0ab64f1ec64fd58ae0e449eb9edbccfb51050a`: Windows 47130347392 (PR) and 47130331141 (push), 824 Core + 112 Plugin = 936 tests without failures; plugin DLL ABI 47130347268; installer E2E 47130347435; short soak 47130347291; live acceptance 47130347438 8/8 (three Athens RSS: 20 items each, route `DirectOrLocal`; Eurostat schedule 463 events with no related source change, so the Pass 59 reset is treated as probably transient). Source-built OPSIS 3.0.0.3600 host `a87fba342d1afbeddf8136fb48702eeb15297b2d` and Media Suite: 47142176031 (workflow_dispatch with `crawler_ref`; Crawler 824 + 112 and Chronikologio 210 + 81 tests, both plugins loaded with DLL 1.0.0.0). Not an installed host.
- Security 47143345486 (test-only branch commit 70969c3, source checked out as the exact candidate): Defender with signatures 1.463.586.0 (age 0) found no threats in the rebuilt setup and portable zip; trace scan clean; gitleaks v8.21.2, 473 commits, no leaks; six projects without known vulnerable packages. Rebuilt assets are not proven bit-identical to any other build.
- 30-minute soak 47142119466, 360 samples per tier, all passed, each followed by a passing 2-minute idle demand guard. Low / Balanced / High: mean CPU 0.47 / 0.63 / 1.2 % of all logical cores; private memory early-to-late median change +2.51 / +9.05 / +4.72 MiB; peak private 58.45 / 127.88 / 62.05 MiB; GDI handle change 0 in all three (peak 30). Balanced shows the largest growth and peak: 30 minutes on a hosted runner do not exclude a slow leak, so it stays an observation for a longer or physical run.
- A01 (documentation only): the original numbered texts of GIGA 18–60 and the ten host proposals were not found. `docs/RECONSTRUCTED-GIGA-AND-HOST-REQUIREMENTS.md` maps what is recorded (tasks 1–26, as groups) and the reconstructed host themes H1–H10 to existing code, and marks tasks 27–60 as unknown. A01 stays open; nothing is closed or deleted by it.

## Unreleased — post-0.30.1 Pass 59 (2026-12-03)

- Pass 58 exact 75a427ffea14a9dc15b7a9ebb1f27ad25c176aa6: Windows 47085541565 (812 Core +112 Plugin, zero warnings/errors), installer 47085541506 (9/9), ABI 47085541658, security 47085687916 (fresh Defender, zero leaks in 466 commits, no known vulnerable packages), short soak 47085541669 (CPU .62% active/.02% idle, GDI delta 0, idle memory +.07 MiB, demand guard PASS) and actual host 47085695870 passed. Live 47085541712 returned 71 Eurostat observations; Athens RSS 3/3 blocked by proxy. Pass57 long soak 47084294397 remains independent. Actual lexical overlap report zero whole-file duplicate groups / zero repeated 12-line windows, not semantic proof.
- Reconcile current main 032d09fe05c8c321b8016966a62fbff0234bc33a (74 disjoint presentation/documentation/workflow files, no conflicting blobs against f35d5c02ff66e625a9071830b960f24f0384ea89) with Pass58, retaining both histories. No private UI source or binaries moved into this repo.
- Extend existing RedirectGuardHandler with a single route classifier shared by admission and sanitized live diagnostics, no changes to allowed routes. Tests cover route classification and a local CONNECT 200 followed by rejection of untrusted TLS. Existing fixed BLS/dividend/ICS adapters now reuse the bounded streaming reader already used by Eurostat, preserving provider status/refusal and cancellation, four oversized-body regressions. Live workflow also triggers on existing transport and download changes. No new provider, credentials, timer, service or cache. Exact new checks pending.
- UI diagnostic 47085867204 failed at checkout (private Opsis.UI, repository not found from OPSIS runner), before UI build. Prior UI repo failures lack logs; no proof of source failure. Requires owner-configured private read access or functioning private-repo runner; never publish private source or use credentials in code. SDK2, physical Windows, licensing, signing and wider roadmap remain open. No release or version bump.

## Unreleased — post-0.30.1 Pass 58 (2026-12-03)

- Pass 57 exact cf06cfa3032745f557b33d39296bd304f0db2b9e: Windows 921 tests, installer 9/9, ABI, security with fresh Defender, short soak and real OPSIS/Chronikologio host 47083476451 passed. Long three-tier soak 47084294397 remains independent. Actual source overlap log: 278 C# files, zero exact duplicate groups and zero repeated 12-significant-line windows; not semantic proof. Live 47083237889 failed three Athens RSS calls due to unverifiable proxy DNS and one Eurostat observation timeout. UI 0.6.1 PR #7 still failed with unavailable logs; no DLL change.
- Extend the existing RedirectGuardHandler transport (no new RSS engine/provider): demand-only verified-IP HTTPS CONNECT through an anonymous configured HTTP proxy, locally filtered DNS results, bounded header read, normal TLS hostname validation, no remote hostname resolution or direct fallback. Unsupported/authenticated proxies and public HTTP still refused. One numeric attempt per connection; no bypass of proxy refusal. Loopback-only regression asserts exact numeric CONNECT and refusal; authenticated proxy remains blocked. Real successful tunnel and TLS/proxy compatibility require live verification.
- Existing Eurostat adapter retains sequential requests, both required series and caller cancellation, but gives each series a separate 30-second deadline and streams through shared DownloadPolicy 1 MB cap. Live acceptance deadline 65 seconds; no retry or polling. Added cancellation regression. Prior certified source and active long soak preserved on PR #50; independent new candidate gates required. No main merge, release or SDK2/physical certification.

## Unreleased — post-0.30.1 Pass 57 (2026-12-03) — combined candidate, validation pending

- Preserve exact Pass 54 1c25d97e76d84e488f526b1dddec9db67d2002aa: 782 Core + 90 Plugin tests, 9/9 installer, live/ABI/short soak all passed. Security 46951229957 rebuilt exact source, both hashes and Defender scans clean, trace clean, 464 commits/no leaks and six projects no known vulnerabilities; signature update errored. OPSIS source-built host gate 47048294699 passed (host 8cfb2163ae5fa7d15d197d78b6c93972fc16abf0, Chronikologio 1a2ef201e7fc2748e56379aa62973f3743c3bf96): 61 host, 872 Crawler, 291 Chronikologio tests; real host loaded two DLLs 1.0.0.0, calendar replaced, san-simera feed. Electron Media Suite integration passed; not installed physical or SDK2 certification.
- Reconcile divergent GIGA 1K and staged GIGA 2I/3 source 043526bcaa0b8ecd0a3a8ff8890957e6a806891c (GIGA2I Windows 46422714970 success; 1K installer 9/9 and three-profile 30-minute soak at earlier SHA). Compare both against common main f35d5c02ff66e625a9071830b960f24f0384ea89. Transplant disjoint changed files by exact Git blob identity; combine compatible overlapping changes explicitly: AppConfig bounds/recovery retaining calendar Merge, QuoteStore cold retention and existing free-provider policy, existing ticker renderer fonts/fade reuse, startup resource measurement and graceful finally, archive non-destructive recovery retaining the newer bounded substring index and exact query ranking, combined regression suites. Preserve certified Pass 54 installer source, existing bounded ICS/JSON import, calendar scheduler, N39 index, provider removal and newer locale/assertion variants. Added archive recovery regression. No new service, key or shared DLL. Existing legacy opt-in Anthropic assistant privacy hardening retained, not a free data provider. No XOOMAR in product. Full combined gates pending; previous candidate stays frozen. Old GIGA source retained; no merge to main, no release, no full semantic overlap review claimed.
- Remaining: real combined Windows/ABI/live/installer/resource/security and exact host, shared UI upgrade, complete SDK2/IPC, current third-party distribution permission, physical Windows/DPI/multi-monitor/GPU/proxy/WebView2/interactive checks, signing and long-run measurement, broader GIGA roadmap items 18–60 not all certified. No version bump or unsupported total percentage.

## Unreleased — post-0.30.1 Pass 54 (2026-12-02)

- Exact consolidated Pass 51 source 7c1b11b4ac50332e65e6f3c5e5b960d450e15685: aggregate Windows 46891404851, live 46891404606, ABI 46891404921, resource soak 46891404625, installer 46891404772 and security 46911634973 passed. Installer 9/9; security rebuilt artifacts passed checksums, Defender, trace, gitleaks and dependency scan; not proven bit-identical to installer E2E artifacts. Pass 53 research source 02e9458f5f0e3cb54fbe746e03d8651f7ff3c411 passed Windows push 46912798660, PR 46912827857, ABI 46912828182 and soak 46912828163. XOOMAR distribution permission is still unverified.
- Transfer only the existing Pass 53 atomic request-budget implementation for SmarterDividends to the consolidated production branch. One process-wide one-minute budget before network I/O; refusal persists across windows, cache remains local, existing timer/button state re-evaluated on reload, visibility and refresh. Keep the existing instance-local refusal path for UI lifecycle tests. Add a 32-way concurrent admission, cooldown and refusal regression using an isolated budget. No new provider, timer, store, ABI or keys; no XOOMAR production integration. Prior certified Pass 51 remains at its exact SHA and PR #47; PR #48/#49 research remains separate. Current ownership checked against the exact source and Pass 53 patch; overlap artifact not independently re-reviewed this pass.
- Opsis.UI PR #6 is now reported non-mergeable; R37 46910756450 has failed test job, no steps, logs HTTP 404 BlobNotFound and dependent host gate skipped. No proven root cause or binary replacement. New consolidated exact Windows/installer/live/ABI/soak and security certification required; physical Windows, signing and SDK2 remain open. No release.

## Unreleased — post-0.30.1 Pass 51 (2026-12-02)

- Pass 50 exact bf1612ec992dfb16aeb510fcbbff8ad6ff72da02: build/test 46830848181 PASS (782 core, 89 plugin), ABI 46830848017 PASS, soak 46830848021 PASS (active CPU 0.86%, private +1.71 MiB; idle 0.04%, +0.47 MiB, GDI 0 and idle demand guard PASS). Live 46830848006 PASS, XOOMAR research HTTP 200, 99 valid estimated dates, attribution/license present; no production integration. Official https://xoomar.com/terms (29 Sep 2026) permits personal/academic/internal use and attributed excerpts but not dataset redistribution or paid product use without agreement. Existing manual/automatic dividends and official Athens link remain; no unauthorized data export or paid fallback.
- Opsis.UI 0.6.1 candidate 7b200870614f2d061277f4e2fede712eb1c1629d CI 46830766213 PASS: 221 library, 89 Crawler, 95 Chronikologio tests, same DLL SHA256 7E908B3B84CC3336C35336DB5E00597330E03D16086E9E0FAEA09F29A8CD961C, real OPSIS 3600 two-plugin smoke passed. Latest UI master advanced 77 commits; all five original patch-owner files were unchanged, reapply to R37 in UI PR #6 (184332b7c0121bcc150fea448b575cbdb0391fd3), preserving concurrent work. No deployed DLL replacement yet.
- Installer hidden upgrade: actual artifact 15577012220 new-setup.log shows no PID-scoped shutdown event at first lookup, then normal safe abort after 15s; no program files replaced. Root cause of event absence not conclusively known (cold startup timing plausible). Reuse existing listener, register before TickerHost initialization and defer callback until normal teardown is ready. Existing installer bounded wait now retries opening the event for path-verified PIDs not yet successfully signalled. No forced kill, new IPC, additional timer, or bypass of existing mutex. Existing same-candidate hidden E2E remains required. Exact new tests pending. No merge or release.


## Unreleased — post-0.30.1 Pass 50 (2026-12-02)

- Corporate calendar: existing public SmarterDividends adapter now also supports optional automatic refresh on the existing hourly calendar timer, one day per tick rotating today and the next six days. Default off; macro-only selections preserved, dividends-only/all sources choices added, serial/cancellable, shared manual cooldown and cache, refusal stops dividends independently. No new scheduler/provider/store/key. Real official Athens financial calendar link replaces generic announcement button; RSS presets retained. STA regression covers timer disposal, independent block and seven-day rotation. Automatic earnings endpoint still requires actual public response/terms acceptance; XOOMAR and EarningsNxt docs advertise keyless calendars but direct web retrieval failed; no active integration or paid fallback. Prior Pass49 build/ABI/soak/live green; installer 46824328909 now builds and passes 7 of 8 other jobs, hidden-upgrade scenario fails setup exit 1; separate issue, do not claim complete installer. Existing source owners reused. No release.


## Unreleased — post-0.30.1 Pass 49 (2026-12-02)

- Consolidated Pass 47 source a3333c2b3b37feeed79e20697cc3ff6c85903332: aggregate Windows build/tests, keyless live sources and ABI passed; security run 46823365461 passed with 448 ancestor commits scanned, zero leaks, no Defender detections on rebuilt installer/portable, SHA256 and trace scan passed, six projects no known vulnerable packages. Installer run 46823301374 compiled setup successfully but failed at release.ps1 line 116, removing portable-stage (directory not empty); remaining E2E jobs skipped. Prior passing installer cannot certify this candidate. No evidence that Defender caused the transient filesystem failure.
- Repair existing release script only: guarded literal generated-directory cleanup with bounded retry and strict final failure, isolated unique portable stage, check robocopy result, open/verify archive contains executable, dispose zip before cleanup. No skipped verification or relaxed installer gates. Resolve five xUnit analyzer warnings reported in aggregate installer build with equivalent assertions; no production runtime change. Exact candidate retest required. Prior frozen Pass 42 archived, current consolidated Pass 47 retained until these fixes pass. SDK2/shared UI, real-device tests, signing and automatic free corporate earnings coverage remain open. No merge or release.


## Unreleased — post-0.30.1 Pass 47 (2026-12-01)

- N22/N23 and documentation: migrate Pass 46 bilingual ICS classification dialog/filter and candidate guide/history into the existing Loc resource system. Added 13 keys in each of 14 embedded locale JSONs (182 translations), including accessible names and cancel label. Greek/English and 12 other languages share one lookup; preserve stable category IDs, RTL dialog and original published history. New translation strings are assistant-authored; native-speaker and full interactive layout review remain open. Regression checks presence/nonempty values and unique guide/history across 14 languages; no new translation engine or data service.
- Pass 46 CI still running at preflight. Previously certified Pass 45 and frozen Pass 42 remain unchanged. Automatic future earnings dates, SDK2/full return communication, coordinated UI upgrade, physical tests and signing remain open. Exact Pass 47 gates pending. No merge or release.


## Unreleased — post-0.30.1 Pass 46 (2026-12-01)

- Passes 44/45 all four exact Windows gates passed. Pass 45 run 46583603930: 781 core + 88 plugin tests, zero failures; live sources 46583603844 and ABI 46583603894 passed; soak 46583603923 active CPU 0.68%, private delta -1.01 MiB, idle CPU 0.02%, private +0.09 MiB, GDI 0, idle demand guard passed. Frozen Pass 42 installer/security and OPSIS checks remain historical evidence, not automatically certification of newer source.
- N22/N23: reuse bounded local ICS import and stable UID merge, with explicit user-entered source/country/category (other default; macro, results, ex-date, payment). No inference from titles, no network/credential/store. Existing JSON behavior unchanged. Regression checks UID, date-only, provenance, roundtrip and invalid metadata. Existing filter gains other. Shared AboutTexts guide/history gains Greek/English candidate note (unreleased label, no invented version); other languages currently use English for these additions, not fully localized. Automatic future earnings source remains open. Exact new tests pending; no release.


## Unreleased — post-0.30.1 Pass 45 (2026-12-01)

- Real OPSIS development compatibility run 46582910182 PASS against frozen Crawler Pass 42 and corrected Chronikologio producer `76d45f3079c02dbdba07288ccb14a904cf039065`: ar-SA/th-TH/el-GR each produced and consumed 12 actual feed lines, unchanged writes suppressed, expiry and native-feed precedence passed. Host loaded both plugins and calendar replacement, shared ABI 1.0.0.0. Core 304 and plugin 95 Chronikologio tests; Crawler 775/88. Does not certify SDK2 or full bidirectional IPC.
- Existing calendar Merge storage cap previously kept the latest 1,000 dates, potentially dropping today's and nearby releases under large imports. Reuse its sole stable-ID merge, keep 1,000 cap, rank next 90 days then prior 90 days then nearest remaining dates on overflow; date-only uses local date, timed uses UTC date, impact/stable ID tie break. Chronological stored order, last same-ID update wins, no extra data/store/timer/provider. Deterministic clock test covers overflow, recent and near-term retention, date-only versus timed, update and idempotence. Existing config normalization, import, provider refresh and backup use the same owner. No guarantee that >1,000 near-term events can all fit. Prior verified overlap report retained. Pass 44 live free-source gate passed, other exact gates still pending at preflight. Pass 45 staged separately, exact tests pending. No merge or release.


## Unreleased — post-0.30.1 Pass 44 (2026-12-01)

- Frozen Pass 42 source `5f98bfdb6e9ae7e790fa49c7d5dab92a890265f8` retains full prior automated certification: 775 core + 88 plugin tests, eight live free sources, nine installer jobs, resource soak, source-built OPSIS 3600, security rerun 46580884506 (414 commits, no leaks; Defender and trace/checksums clean; six NuGet projects no known vulnerabilities). PR #30 remains frozen; this new work is separate. Overlap audit 15453594197 found zero exact duplicate files and one independent UI fixture clone; no parallel owner added.
- Free-source policy gap: BLS/Eurostat view requests previously could repeat automatically after HTTP 401/403/429. Reuse existing view request state/timer and shared status predicate; latch affected endpoint for current window lifetime, disable its manual button, keep other source available, dispose timer if selected providers all blocked, preserve data. Existing keyless dividend path reuses predicate. Indicators likewise stop only affected endpoint. No new timer/service/storage; transient errors keep existing behavior. Added status and STA lifecycle regression.
- Cross-app compatibility: host SDK2 work already exists in OPSIS development branches; do not fork its ABI. Fixed real Chronikologio FeedExchange schema-1 Gregorian producer dates in san-shmera PR #35 SHA `76d45f3079c02dbdba07288ccb14a904cf039065` (ar-SA/th-TH/el-GR fixtures); existing Crawler reader is invariant already. OPSIS PR #38 SHA `8d8ebc6dab9074ea64eb9069592fff4694003a40` pins new producer and adds real producer-to-reader Windows probe for actual data, expiry, no unchanged writes and native ownership. Existing registry operations remain non-atomic; full SDK2/return events, native Media Suite, installed physical lifecycle and release still open. New exact tests pending, no merge or release.


## Unreleased — post-0.30.1 Pass 42 (2026-12-01)

- Pass 41 actual live Windows run 46577614182: all three official Athens RSS feeds returned 20 records each, SmarterDividends 222 declared entries, BLS/Eurostat observations 66/71 and schedules 313/463. No credentials. ABI passed; other exact checks still running at preflight. Publication dates are not forecast earnings dates.
- Existing AnalyticsForm indicator view now has selectable individual monthly series, plotted using the existing drawing surface and a chronological reference-month axis. Do not mix CPI index points and percentages, interpolate missing months or fetch when switching series. Preserve underlying rows, attribution and flags. Supports negative and constant values, independent source refresh, DPI-aware axis margins, scrollable toolbar, responsive columns. Core series helper and STA rendering/filter regression added. No new provider, credentials, data store, or scheduler. Exact Windows tests pending. No claim of full visual acceptance, SDK2 or release.


## Unreleased — post-0.30.1 Pass 41 (2026-12-01)

- Pass 40 exact 6aee3deb548c49caf29961ecdbfa2340c38625aa: 770 core and 87 plugin tests passed; live BLS/Eurostat and public SmarterDividends passed, 222 declared ex-date/payment entries without credentials; ABI passed, soak still running at preflight.
- Free-provider audit: Pyth official upgrade documentation requires credentials for Hermes prices since 2026-08-26; remove its active network request and retry path in the existing FredEnergyProvider, retain public FRED/EIA and existing opt-in Yahoo compatibility. Preserve historical parser/tests and constructor signature; no new quote service. Official Athens RSS page publishes issuer announcements, corporate actions and financial data links; add three optional presets to existing AppConfig.PresetFeeds (not defaults), reuse existing RSS engine and tests. Add real opt-in endpoint tests; web retrieval of XML was inconclusive, no live RSS acceptance claimed yet. Earnings date extraction and broader coverage remain open. Legacy optional Anthropic assistant requires a key, separate from data sources; not removed without scope confirmation. Source documentation updated. Exact CI pending; no merge/release.


## Unreleased — post-0.30.1 Pass 40 (2026-12-01)

- Owner corrected scope: free means no API key, registration, trial, subscription or payment. Alpha Vantage was an assistant-initiated choice and is rejected, not a feature to finish. Replace its active adapter, credential UI and tests with one public SmarterDividends date lookup for declared US-listed dividends, source attribution and link, bounded response, session reuse and conservative cooldown; no paid fallback or scraping. Verified public JSON endpoint (115 rows on 2026-12-01) and published free terms before implementation; exact Windows production parser test pending. Add direct official Euronext Athens announcements link without claiming automated earnings ingestion. Preserve imported earnings/dividends, categories, existing store and ABI. Corporate earnings automatic coverage remains open, not artificially marked done. Enforce owner rule in CLAUDE.md and source docs; historical entries retained only as history. Pass 39 exact Windows build/ABI/soak green. No merge or release.


## Unreleased — post-0.30.1 Pass 39 (2026-12-01)

- N22/N23/N29 UI completion: inspected Pass 38 existing calendar, analytics, shared store, source docs, requirement file and test paths. Put navigation first in existing scrollable toolbar, show calendar-only and digest controls on relevant pages, add explicit category filter and complete JSON backup of stored calendar (not the filtered 300-item view), fit event/details columns to available width. Preserve existing ICS/filtered JSON export, automatic refresh lifecycle and atomic writer. Add STA minimum-window layout/filter regression and reject corporate responses echoing a credential of at least eight characters; regression included. No second UI/store/service or ABI. Full visual multi-DPI/translated UI and real corporate key acceptance remain open. Prior audit artifact metadata checked but overlap contents not independently reviewed; no full source-audit claim. Pass 38 ABI and live macro sources green, build/soak still running at preflight. Existing source-policy documentation updated; exact Pass 39 CI pending. No merge/release.


## Unreleased — post-0.30.1 Pass 38 (2026-12-01)

- Pass 37 e1595616bfec504c4b94ce6cbbb46aa6dad95f5c: all four Windows gates passed. Core 768, plugin 86, live BLS 66 and Eurostat 71 monthly observations; calendar 313/463 events. CPU active 0.90%, idle 0.01%, private delta -0.62/+0.08 MiB, GDI delta 0. 
- N22/N23: optional Alpha Vantage documented EARNINGS_CALENDAR (CSV, expected dates and EPS estimates) and DIVIDENDS (JSON, declared ex/payment dates). One explicitly requested symbol and endpoint per call, shared bounded HTTP policy, no redirects, no key storage, no polling; masked per-request key dialog in existing calendar view. Date-only records, source labels, stable IDs, no inferred dividend currency or confirmed earnings timestamp, no actual EPS fabricated. Uses existing merge/save and category views. Regression covers quoted CSV, mismatched symbols, unknown units, missing dates, provider error and input rejection. The demo endpoint returned a key-required response, so real corporate provider acceptance remains blocked without a valid user key; no claim of live certification. No new store or ABI. Official docs: https://www.alphavantage.co/documentation/ . New exact CI pending. No main merge or release.


## Unreleased — post-0.30.1 Pass 37 (2026-12-01)

- Pass 36 exact 8cc08ab5249ab4ed0ac8db95d2788c5e535418c9: 766 core/86 plugin tests, ABI and resource soak passed; live BLS data 66 observations, BLS calendar 313 and Eurostat calendar 463 events. Active CPU 0.61%, private delta -0.95 MiB, idle CPU 0.02%, private delta +0.08 MiB, GDI delta 0. Pass 35 installer nine jobs and source-built OPSIS 3600 compatibility passed (46569354930 and 46569412299).
- N29 Eurostat observations: fixed EU-27 HICP annual inflation (new 2026 prc_hicp_minr, coicop18=TOTAL, RCH_A) and seasonally adjusted monthly unemployment (une_rt_m, PC_ACT, TOTAL/T/SA), using documented Statistics API JSON-stat 2.0. Validate all dimension codes and singleton sizes before mapping sparse positions or dense arrays to actual monthly dates; preserve flags, negative inflation, missing cells; at most 36 months each. Reuse shared bounded HTTP policy and existing indicator view, independent provider refresh retains other source, no timer or persisted store. Official API docs https://ec.europa.eu/eurostat/en/web/user-guides/data-browser/api-data-access/api-detailed-guidelines/api-statistics ; actual endpoint retrieval was unavailable through web inspection, Windows live test added and pending. Corporate feeds, forecasts and full SDK2 remain open. No release or merge.


## Unreleased — post-0.30.1 Pass 36 (2026-12-01)

- N29 published observations: use official BLS public API v1 multi-series request (https://www.bls.gov/developers/api_signature.htm), CPI-U all items NSA CUUR0000SA0 and civilian unemployment rate SA LNS14000000. Existing calendar HTTP policy shared, one explicit bounded request, no key, retries, timer or persisted store. Parse documented Results array and object variant, accept only requested series and valid months/numeric data, preserve footnotes, require both series; latest 36 monthly observations per series. Existing AnalyticsForm gains localized on-demand view, source links, reference month and retrieval time separate from release dates, cancellation on navigation/hide/dispose, failed refresh retains session data. No forecasts, event matching, live Eurostat values or corporate feeds claimed. Fixture and opt-in real endpoint tests added. Fix nullable frame warning CS8604 in existing TickerCanvas by capturing allocated frame. Pass 35 build, ABI, live schedule and resource soak passed; aggregate installer and refreshed OPSIS host tests pending at preflight. Pass 36 exact Windows gates pending; no merge or release.


## Unreleased — post-0.30.1 Pass 35 (2026-12-01)

- Development-host certification: OPSIS PR #38 run 46505464819 passed against OPSIS e43036fef15d3717e3d581ef2f2af7be64859474, Crawler 3c0fd713bd7a9f1a47b208bdfe3d33c52c77c154 and Chronikologio da439bed3751024483e945ecd129c845f123c194. Actual host log: plugins=2, replaced=True, widget=calendar, both DLLs 1.0.0.0, feeds=san-simera. Crawler 759 core/86 plugin, Chronikologio 301 core/95 plugin, prior Electron Media Suite 152 tests. This is a source-built 3600 development host, not an installed release, SDK2 or native Media Suite certification.
- Pass 34 c1ec0638ec560edd87318d15cca917b035c2549a: 761 core and 86 plugin tests, ABI/soak and live sources passed; 313 BLS/463 Eurostat events. Pass 35 extends the existing calendar store and export: retain imported numerical enrichment on a same-source, same-title, same-time schedule update; do not carry it to changed release identity/time/period/unit. Export selected calendar entries as JSON preserving the existing schema, including figures/provenance, alongside ICS. Use existing atomic SafeFile writer and TrySaveConfig with rollback on false; normalize configuration through existing Merge, including null IDs. Tests for enrichment, cancellation, roundtrip and malformed rows. No automatic financial figure or corporate calendar provider, no new store/ABI or service. New Windows gates pending; not merged or released.


## Unreleased — post-0.30.1 Pass 34 (2026-11-30)

- N14/N15: fixed term-trend undercount caused by reusing the 300-result display limit; existing NewsSearch exact matcher now exposes an internal bounded result path (maximum 5,000 input news, unchanged display cap). Limit to selected time window before ranking; reject terms without supported tokens. Regression covers 420 matching headlines and empty/short queries.
- N22/N23/N29: existing AnalyticsForm calendar gains historical 30/90-day selection and release differences (actual minus forecast/previous) for stored entries with explicit unit and invariant plain numeric values; no guessed unit, decimal separators, live data or directional sentiment. Existing categories and UI window reused, Greek/English controls and note. Added numeric/missing/ambiguous value tests. Official live schedule acceptance already passed in aggregate PR #30; live actual/forecast values and company schedule providers remain open. No new service, ABI or data store. Separate branch from aggregate PR #30 preserves active resource/installer and OPSIS 3600 development cross-app tests. New exact Windows checks pending; no merge or release.


## Unreleased — post-0.30.1 Pass 32 (2026-11-30)

- Actual Pass 31 Windows logs (46503135841) confirm BLS 313 and Eurostat 463 parsed events, 2/2 live tests; 46503136195 reported 759 core and 84 plugin tests passed (ordinary live tests are opt-in); 46503135820 ABI passed. 46503135844 active CPU mean 0.73%, private memory delta +0.57 MiB, GDI delta 0; idle CPU 0.02%, private memory delta +0.07 MiB, GDI delta 0, optional services demand guard passed. Exact tested SHA f08c7ec3f923216e755cdd07f4240978f8c953bc.
- Cross-app preflight: inspected actual Chronikologio producer at gs-applabs/san-shmera e100ed17a55839d42a9f10efd5196209c878a1e6, FeedExchange.Build/TryWrite and ChronikologioPlugin.Start/Stop; schema 1 key, titles, region/language, days/date/lines, same per-user directory and atomic replacement verified in source. Consumer now parses dates using invariant Gregorian culture and retries temporary IO/lock failures on its existing timer rather than discarding today's registered lines; drops previous-day data on a failed read. Added two Windows regression cases (writer schema fixture with non-Gregorian culture, exclusive file lock). Producer date formatting still culture-sensitive; writer runtime and actual OPSIS 3.0.0.3600 installed-host interoperability remain open, as does atomic registry ownership requiring host contract changes. No duplicate feed engine or ABI. New aggregate branch from Pass 31, single PR to main contains prior staged changes; no release or merge. New exact-source checks pending.


## Unreleased — post-0.30.1 Pass 31 (2026-11-30)

- Actual Windows live acceptance run 46455006152 failed both providers: BLS successful HTTP response but no supported events, Eurostat HTTP 406. Pass 30 and acceptance branch Windows build/tests, plugin ABI and resource soak passed (46454248677/48787/48684 and 46455005905/05935/05857), including the new STA lifecycle test. Correct provider-specific floating-time handling using documented BLS Eastern Time (https://www.bls.gov/schedule/2026/) and Eurostat Luxembourg timezone (https://ec.europa.eu/eurostat/news/release-calendar); manual imports still reject unspecified timed entries. Known equivalent Eastern aliases supported; unknown explicit zones and ambiguous/invalid times still refused. Broaden ordinary HTTP Accept content negotiation for file responses without retrying refusals or bypassing controls. Add safe diagnostic shape/count reporting for empty parsed provider responses, regression and live workflow path trigger. Exact BLS rejection cause not yet established; Eurostat endpoint remains candidate until successful live acceptance. No claim of fixed live providers before results. No new service, ABI or release.


## Unreleased — post-0.30.1 Pass 30 (2026-11-30)

- N29: reuse the existing BLS/Eurostat download and parser to return source-prefixed explicit cancellation IDs, including cancellation-only responses; remove only matching IDs, never infer cancellation from absence. Keep the public fetch wrappers and manual import behavior. Add optional hourly refresh for BLS, Eurostat or both in the existing calendar view (session-only, off by default, first automatic refresh after one hour); allocate timer only when visible and selected, dispose on leaving/hiding/closing, cancel in-flight downloads, serialize requests, avoid unchanged configuration writes. Added fixture regression for cancellation scope, absent and manual entries. Conflicting active/cancelled entries favor explicit cancellation; sequence/version reconciliation remains open. Actual source retrieval and installed UI acceptance still unverified. Pass 28/29 Windows build/tests, plugin ABI and resource soak passed. Exact Pass 30 CI pending. No new service, ABI or release; prior overlap artifact not independently retrieved.


## Unreleased — post-0.30.1 Pass 29 (2026-11-30)

- N29: Eurostat schedule adapter over the existing BLS download/ICS parser and shared calendar UI, with date-only events represented explicitly, rendered without a fabricated time, filtered by calendar date, and exported as DTSTART;VALUE=DATE. Existing timed entries remain compatible. Manual ICS import now supports date-only events too. Separate source-prefixed IDs and one cancellable UI request for both providers; no new scheduler, store or ABI. Eurostat officially advertises ICS (https://ec.europa.eu/eurostat/web/products-eurostat-news/w/wdn-20260105-1); the candidate fixed endpoint is reported by a third-party integration and could not be retrieved by the web tool, so live interoperability remains unverified. Fixture tests cover source, date-only selection and roundtrip. Cancellation reconciliation and actual/forecast figures still open. Reviewed existing callers and configuration; independent prior overlap artifact not retrieved. Stacked to preserve active checks; exact Windows validation pending. No release.


## Unreleased — post-0.30.1 Pass 28 (2026-11-30)

- N29: on-demand official BLS schedule download integrated into the existing economic calendar UI. Fixed official HTTPS endpoint documented by BLS, no redirects or cookies, 20-second end-to-end cancellation, 1 MB buffered response cap; existing ICS parser and calendar store reused. Source-specific stable IDs, update without duplicate entries, manual entries retained within existing 1000-record cap. Cancel when leaving calendar or disposing window; failed/empty responses do not alter existing entries. Shared merge for JSON/ICS and online updates. Fixture tests cover endpoint, source, merge, empty response and redirect rejection. Official endpoint advertises text/calendar; actual Windows endpoint retrieval not verified. Live actual/forecast figures, Eurostat endpoint integration, dividend/results schedules, provider cancellation reconciliation and unattended refresh remain open. No new timer, persistent store or ABI. Stacked to preserve active tests; exact Windows validation pending. Existing owner and callers reviewed; no independent prior overlap artifact retrieval. No release.


## Unreleased — post-0.30.1 Pass 27 (2026-11-30)

- N22/N23/N29: add bounded offline iCalendar import to existing EconomicCalendar and P2InsightsForm JSON import, no second calendar store. Accept explicit UTC or known TZID timed VEVENTs, fold lines, unescape summaries, hash stable UID, reject malformed nesting, ignore cancelled/recurring/date-only/floating/unknown or ambiguous times and unsafe URLs. Imported ICS classified as macro with generic source/country by default; no claim of provider authenticity. Existing merge and export retained. Added fixture regression for UTC, US time zone, alarms, folded text, cancellation, roundtrip. BLS and Eurostat publish official ICS subscription schedules (https://www.bls.gov/help/hlpiCAL.htm and https://ec.europa.eu/eurostat/web/products-eurostat-news/w/wdn-20260105-1). Automatic refresh, source-specific metadata, cancellation reconciliation of previously imported entries, and dividend/results coverage remain open. No live HTTP or scheduler added. Checked current source and existing callers; prior overlap artifact not independently retrieved. Exact Windows CI pending; no merge or release.


## Unreleased — post-0.30.1 Pass 26 (2026-11-30)

- N39: implemented demand-built bounded in-memory full-text substring candidate index in existing NewsSearch/NewsArchive. Hashed bigram postings use at most 632 KiB for 5,000 archived stories (excluding existing snapshot references/objects); hash collisions are verified by the unchanged exact normalized match, source/date/topic filters and ranking. Build only on nonempty search terms, invalidate on added/changed/pruned stories and archive clear; no new persistent data, provider, scheduler, UI or database. Reviewed existing AnalyticsForm caller, NewsSearch.Find callers, Breaking.Normalize and archive tests; retained substring semantics including Greek accents and CJK. Added regression against live search for multiple queries, source/date filters, false-positive verification, change, reload, retention and clear. Exact Windows CI and runtime performance measurements pending; no claim of measured speedup. Earlier overlap artifact not independently retrieved. Stacked on Pass 25 to preserve active checks. No release or merge.


## Unreleased — post-0.30.1 Pass 25 (2026-11-30)

- N07/N39 archive reload integrity: reviewed existing NewsArchive, NewsSearch, BoundedLocalFile, NetGuard, DataCache, TickerHost archive ownership and Analytics030Tests at Pass 24 `558b5ae6`. The archive checked only initial file size and accepted persisted local/invalid URLs that Observe rejects. Reuse BoundedLocalFile for the existing 32 MiB cap, retain BOM-aware loading, reapply public-URL and nonblank-title validation to stories and changes, normalize missing source and bound summaries to 600 characters as on ingestion. Added one regression covering mixed persisted entries, changes, BOM and oversized files. No new cache, index, timer, service or format. Full-text index, external calendar source, exact Windows and current OPSIS host acceptance remain open. Prior overlap artifact not independently retrieved. Staged on a separate stacked branch so Pass 24 checks are not canceled; no release or merge.


## Unreleased — post-0.30.1 Pass 24 (2026-11-30)

- Family feed ownership: reviewed the existing FamilyFeedBridge, TickerHost call sites, shared PluginFeeds contract mirror, and FamilyFeedBridgeTests at main `f35d5c02`. A rich-only in-process publisher was not recognized by the bridge, and the shared Unregister method removes both text and rich entries. The existing bridge now defers to rich publishers during Sync and avoids unregistering their feed during Reset. Added two regression cases for rich-only and later rich publishers, file expiry, reset, and fallback recovery. No new service, scheduler, ABI or version change. Existing shared registry operations are not atomic across the separate Find/Unregister calls; concurrent publisher mutation remains a host/ABI review item. No Windows validation claimed yet; prior overlap evidence is historical and its raw artifact was not re-read in this pass. Standalone writer interoperability and current OPSIS 3.0 host acceptance remain open.


## 0.30.0 — candidate maintenance (2026-11-27)

- Reorganized settings and fixed independent taskbar background material selection, primary/secondary appearance routing, visibility recovery, and repeated compositor updates. Added real HWND and UI action regression checks.
- Preserved topic identities, improved RSS timeouts and redirects, and hardened live previews.
- Unified Help / Instructions, License and Version History in the GearWin layout; localized navigation and current candidate history, single embedded repository MIT license, keyboard F1. Candidate changes are not a separate release; verification is tracked in the quality audit.


### 0.30.1 — 2026-11-28: release of the Pass 1-23 maintenance line

- Publishes the cumulative maintenance work after v0.30.0 (Passes 1-23 below, runtime candidate `2f2616ce` plus documentation): demand-scoped services and cancellation, bounded RSS deadlines, cache/icon/write limits, taskbar flicker and material fixes, graceful installer shutdown with payload verification, help/history/licence tabs, family feed and map window fixes. v0.30.0 was already published, so the product version is 0.30.1 (plugin and contract ABI stay 1.0.0.0).
- Published 2026-11-28 as `v0.30.1` (Latest) from merge `b6cb8697` after main build/tests and installer E2E 46114588333 (8 jobs) passed. The handoff section below is history.
- Release gate fix: `WorldCatalogTests` shares the "custom places" collection (`GreekCities.Custom` is global; a parallel `AppConfig.Normalize` made the pull-request run fail 1 of 750).
- Final candidate `5ac4e79` (PR #18): Windows build and tests 46111307505 / 46111302094 (750 Core + 81 Plugin, 0 failed), plugin ABI 46111307460, installer E2E 46111307484 (all jobs), extended soak 46111307818 (Low, 30 min active: CPU 0.52%, private memory +9.04 MiB, GDI 0, SafeFile +0.476 MiB; 2 min idle: CPU 0.02%, +0.52 MiB, GDI 0, no writes, demand guard passed). Not verified: physical Windows 10/11, multiple screens/DPI, GPU, UAC/SmartScreen, installed-host lifecycle, multi-hour run, Authenticode.
- Resource evidence: extended soak 46108370603 (Pass 21, 30 min Low) private memory -2.99 MiB, GDI 0, CPU 0.53%; the +74.31 MiB of Pass 17 (46105509202) did not repeat. This is a smoke measurement, not a leak-free certification.

### Release handoff — 2026-11-28 (Pass 23 runtime, documentation-only successor)

**Do not release from main or the older head of PR #15.** Runtime candidate is `2f2616ce4280be150a0605799e2670ea5b3334dc` (Passes 18–23 cumulative); this successor changes documentation only. The dedicated branch `release/030-claude-final-gate` is the canonical release-handoff branch, with a separate draft validation PR to main. Check its exact HEAD, CI and tree before packaging. PR #15 still holds Pass 21 `b1b7221` while its extended soak 46108370603 is running; do not cancel it or merge competing PRs. When the final candidate is verified, use only one PR for main, preserve history and close the superseded draft without merging. Do not silently substitute an older source. The owner requests Claude Code to perform the next release, not this session.

**Verified exact runtime evidence**
- [Windows push CI 46109057013](https://github.com/gs-applabs/OpsisNewsCrawler/actions/runs/46109057013), SHA `2f2616ce`: Release build succeeded, 750 Core + 81 Plugin = 831 tests passed, zero failed/skipped. Settings/layout (en/el/de/ar), hygiene, recovery and release-version checks passed. PR-specific screenshots were skipped on push; final PR should capture them.
- [Real OPSIS host CI 46109175880](https://github.com/gs-applabs/Opsis/actions/runs/46109175880), [evidence artifact](https://github.com/gs-applabs/Opsis/actions/runs/46109175880/artifacts/15249061332), isolated OPSIS PR #21. Host SHA `bea52a8ba9c124df6299dbbd76ffd89f4805ed81` = R81 `cae751ab` plus two CI pin edits only; Crawler SHA `2f2616ce`, Chronikologio SHA `1a2ef201e7fc2748e56379aa62973f3743c3bf96`. Real host output: plugins=2, replaced=True, widget=calendar, feeds=san-simera, Crawler 0.30.0/Chronikologio 1.2.1, both plugin DLLs 1.0.0.0. Shared ABI/UI6 byte hashes matched; host UI file 0.6.0.0, assembly 0.1.0.0. 291 Chronikologio tests, 59 host Node tests, 152 separate Media Suite tests passed. Host SYSLIB0057 warnings remain host-owned. This is smoke of actual Opsis.exe in VM, not a fully installed physical desktop or comprehensive host lifecycle.
- Pass 23 overlap report: 273 tracked C# files, zero whole-file duplicates, one 12-significant-line overlap (HistoryPageTests:32 / WorldPagesTests:34, distinct fixtures). Eight previous map-form overlap windows eliminated through MapDetailForm. No semantic clone-free certification.
- Pass 21 Windows/ABI/installer green (828 tests); extended soak 46108370603 still running as of handoff. Pass 17 soak 46105509202: active Low 30min CPU 0.44% all cores, private bytes +74.31 MiB, GDI delta 0, SafeFile +0.401 MiB; idle 2min CPU 0.01%, private +0.07 MiB, GDI delta 0, no optional jobs/RSS/visible bar/history or logical writes. Active growth requires investigation, not proof of leak or leak-free status. Do not treat any earlier run as final candidate evidence.

**Claude release gate checklist (no release until reviewed)**
1. Fetch the handoff branch and compare against runtime SHA `2f2616ce`. This handoff only changes Markdown; ensure production/test/workflow trees are identical. Use the actual candidate SHA/merge tree from the final PR. If code changes, rerun exact-source gates and real host checks. Review the permanent cross-check/ownership rule; do not recreate existing functionality.
2. Confirm final PR Windows build, 831+ tests, settings/layout and screenshots, source overlap, ABI DLL and installer E2E (all jobs: fresh Windows 2022/2025, candidate reinstall with visible/hidden bar, published-version upgrade, per-user migration, updater, setup and wizard). Record run/job IDs, conclusions and artifacts. Review any failure before publishing.
3. Confirm final extended soak label, Low active 30 minutes + idle 2 minutes. Read CPU, private memory, GDI, SafeFile logical writes, resource trend and idle demand guard. Compare with Pass 17 and Pass 21 when available. Broad smoke threshold alone is not memory certification; investigate sustained growth, repeat comparable runs if needed. Other profiles and multi-hour testing are not claimed. Physical Windows 10/11, multiple screens and DPI, GPU, UAC/SmartScreen, manual interactions/live network and installed-host lifecycle need separate acceptance. Standalone Chronikologio bridge still needs matching writer and E2E. No Authenticode signature; hashes establish integrity only.
4. Product target remains 0.30.0 unless owner explicitly changes it; plugin assembly/file 1.0.0.0, shared contract 1.0.0.0, Opsis.UI 0.6.0.0. Check existing GitHub tags/releases to avoid replacing an existing published version. If a version increment is required, synchronize project versions, installer, About/Help/history and localization, release note filename, then repeat validation. Keep MIT license and existing Inno Setup; no alternate installer or ABI fork.
5. On clean Windows checkout use existing `tools/ci-hygiene.ps1`, `dotnet restore OpsisNewsCrawler.sln`, `dotnet build OpsisNewsCrawler.sln -c Release --no-restore`, both test projects and `tools/release.ps1` (requires .NET 11 SDK / Windows Desktop runtime and Inno Setup). Use the tested installer artifact if it corresponds to the exact release tree; otherwise rebuild and repeat installer E2E. Validate payload manifest and SHA-256 files; test rollback using existing recovery tool. Use existing generated release assets in `release/0.30.0-assets`, not tracked installers/ZIPs. Publish only one authorized release with matching notes, SHA256 and plugin assets as provided by existing workflow; do not erase previous published releases, user data or rollback snapshots.
6. Before publishing, update current release notes and canonical CHANGELOG with final run IDs, evidence, and residual risks. Keep only the latest release note and canonical history. No main merge or release was performed by this handoff. If gates remain pending or fail, leave draft and report precise blocker instead of certifying.

### Pass 23 — demand-scoped manual Yahoo catalogue search (2026-11-28)

Preflight: read permanent rule and N01–N40 ownership ledger at Pass 22 `01c6dd6`; verified actual Pass 21 overlap report (9 lexical windows, eight map-form windows and one independent test fixture); Pass 21 build/828 tests/ABI/installer green, extended soak still running. Existing YahooSearch/YahooHistory HTTP client and cooldown remain sole provider; SettingsPanel owns user-driven search. Previously a search used CancellationToken.None and temporarily set the global YahooAccess.Enabled flag. Now one cancellable UI request with explicit per-request consent, no global flag mutation; cancel on query/group change, opt-out, leaving Markets, hiding, reload, rebuilding language UI or disposal. Suppress stale completions/errors and protect replacement generation. Existing two-argument API retained. Added offline Core opt-out and STA UI stale-result/cancellation regression via existing Forms029Tests, no new provider or periodic work. Actual Windows run of Pass 22–23 still pending; host integration and active memory investigation remain open. Do not cancel ongoing prior soak; no main merge/release.

### Pass 22 — permanent pre-implementation rule and verified map overlap (2026-11-28)

Pass 21 Windows CI 749 Core + 79 Plugin tests passed, ABI and installer passed; 30-minute soak still active. Artifact 15248418311 / run 46108370596 records actual PR merge checkout `4df5485a`, 271 C# files, zero exact duplicate files and nine lexical windows. Eight windows are overlapping matches between WeatherMapForm and HazardDetailForm (toolbar, painting, browser lifecycle); one is the similar UI setup in HistoryPageTests / WorldPagesTests (distinct functional coverage retained). Consolidate existing map chrome, navigation, WebView2 security/permissions, tile referer, maximize and disposal in one MapDetailForm; preserve weather's deny-all external navigation, hazard's explicit listed HTTPS links and separate content markup. No extra map or provider; close during async initialization guarded, shared owned fonts disposed after children. Regression verifies both link policies and window type/chrome. QuoteStore now uses existing CrawlerDataPaths.Root; whitespace override falls back like other stores. Breaking.IsBreaking default-branch search found comparative corpus test use; retain legacy baseline, not a second production detector. Exact staged caller review still open. Yahoo search cancellation remains next targeted gap.

Permanent owner rule in CLAUDE.md, AGENTS.md entrypoint, and existing CI hygiene guard; audit now logs candidate locations as well as artifact. No auto-deletion and no proof of semantic equivalence from lexical scan. Current candidate not yet compiled on Windows, stage behind active Pass 21 soak. No main merge or release.

### Current source ownership and backlog cross-check — Pass 21 (2026-11-28)

Audit basis: main `811be98`, verified Pass 17 `c282a2f`, cumulative Pass 20 `710708e` (36 ahead, 0 behind, 101 changed files). The complete Git tree returned 499 entries, 170 production/mirror C# files and 101 test C# files. All 271 C# blob identities were unique: no exact whole-file duplicate. This is not a proof of semantic deduplication. The prior 40 Crawler backlog IDs below are reconciled from the retained changelog and current source paths; source presence is not end-to-end certification. The original standalone proposal attachments were not recoverable from the accessible file search; do not infer missing wording.

| ID | Existing implementation / canonical owner | Residual or limitation |
|---|---|---|
| N01 | TopicWatch / TopicMatcher / P2InsightsForm | stable IDs and topic filter; full UI gate |
| N02 | EmergingTopics | existing analysis, not a second trend engine |
| N03 | StoryAnalysis.Timeline / StoryExplorer | existing |
| N04 | StoryAnalysis.Differences | numbers and reported denials; not factual verification |
| N05 | StoryAnalysis.CommonOrigins / PublisherIdentity | heuristic agency grouping |
| N06 | FactCheckSupport.MentionsRetraction | mentions, not an external fact-check service |
| N07 | NewsArchive.Observe / Changes | headline changes, opt-in |
| N08 | NewsGeo.Hint | one unambiguous country or unknown |
| N09 | NewsAnalytics.Entities | text heuristic |
| N10 | NewsSearch.Find | in-memory search |
| N11 | NewsAnalytics.Places / AnalyticsForm.PaintMap | continental schematic, not geocoded event map |
| N12 | same publication geography visual | coverage counts, not factual event heatmap |
| N13 | NewsAnalytics.Relations / PaintGraph | co-occurrence only |
| N14 | StoryAnalysis.Timeline / NewsAnalytics.Trend | reuse existing time series; full UI review |
| N15 | NewsAnalytics.Trend / PaintTrend | existing term trend |
| N16 | AnalyticsForm tiles / Coverage | existing news mosaic |
| N17 | FocusReaderForm / P2InsightsForm | existing |
| N18 | FocusReaderForm comparison | existing two-report view |
| N19 | NewsAnalytics.Coverage | existing publisher coverage |
| N20 | WidgetStudio / WidgetStudioPresets | reuse five existing widgets |
| N21 | AnalyticsForm market tiles / QuoteService | existing market heatmap |
| N22 | EconomicCalendar.Select / imported results | imported JSON; live source not established |
| N23 | same calendar dividends | imported JSON |
| N24 | MarketMetrics.Compare | price benchmark, not total-return benchmark |
| N25 | MarketMetrics.Allocation | currency-separated allocation |
| N26 | MarketMetrics.AnnualisedVolatility | minimum samples required |
| N27 | MarketMetrics.MaxDrawdown | existing |
| N28 | MarketMetrics.TimeWeightedReturnPercent / LedgerValuations | requires valid valuation on each trade day; split limitation |
| N29 | EconomicCalendar imported macro indicators | no new live provider |
| N30 | NewsAnalytics.NearMove | temporal association only |
| N31 | RssNewsProvider / FeedDiscovery | validation and parser tests |
| N32 | RssNewsProvider.Health / diagnostics | existing |
| N33 | FeedActivityPolicy | quiet/dormant detection, not automatic disabling |
| N34 | FeedRetryPolicy.QuietDelay / existing timer | adaptive intervals |
| N35 | RssNewsProvider / RedirectGuardHandler | bounded requests, cooldown, Retry-After |
| N36 | RssNewsProvider conditional GET / 304 tests | existing |
| N37 | DataCache / shared RssNewsProvider | one generated news cache; separate quote/archive stores serve different data |
| N38 | ReadStore / cache/archive limits | 5,000 read entries, generated-cache caps; actual long-run storage gate |
| N39 | NewsArchive.Search / NewsSearch | implemented as scan, no dedicated full-text index |
| N40 | FeedRetryPolicy / RssNewsProvider cooldown | temporary source isolation |

All 40 retained IDs have an identified existing implementation path or narrower implementation; this is a reconciled inventory, not 40 newly completed features. N39 indexing, real live calendar data (if required), accuracy of heuristics and runtime gates are not silently completed. The old P1 table below is historical; its 'not started' for N39 refers to the earlier pre-P2 state. No second implementations of topic analysis, story clustering, archive, gallery, charts, portfolio, alerts, calendar or digest are authorized.

**Exclusive runtime ownership:** Standalone Program and plugin TickerController use the same TickerHost, one host-owned RssNewsProvider, lazy QuoteService/QuoteStore, RefreshScheduler, DataCache, bounded CrawlerEventDispatch and five widget IDs. InstanceGuard protects the normal profile. DeferredDemand owns delayed retry only, not a parallel periodic scheduler. Existing BreakingEngine is the urgent scoring owner; legacy Breaking.IsBreaking remains a possible compatibility overlap to audit for callers, while Breaking.ToPlayableUrl and Normalize are used helpers. Do not delete the whole legacy file. QuoteStore retains an older data-root expression; CrawlerDataPaths is the shared owner for future path consolidation, with probe behavior preserved. Existing SettingsPanel asynchronous Yahoo search uses CancellationToken.None; audit cancellation and stale UI results before adding any new search. These are review targets, not verified identical behavior. Legacy portfolio and transaction ledger intentionally coexist for migration; do not merge balances automatically.

**Cross-app ownership:** Opsis owns capability discovery/broker, trust/permissions and future SDK2/sandbox, shell/DeskStrip, placement, host palette and shared weather. Opsis.UI owns common controls. Chronikologio owns calendar/history; Crawler only consumes san-simera through PluginFeeds or FamilyFeedBridge. Media Suite owns general media conversion/playback; Crawler retains explicit live-news preview and MediaSuiteBridge M3U handoff. GearWin owns general diagnostics/repair/backups. Shared Opsis.UI and ABI blobs at Crawler Pass 20 and Opsis R81 `cae751ab` match exactly (4a5b4e0a1e1ec56780a1f581b79f0b272e3b52bd, 7beb06349daef31ae4c80f2a47a32c7477f1e50d); no new contract or UI fork. Host workflow still pins older Crawler `4d97e29`; exact candidate dual-plugin runtime is open. The 10 later SDK/host-owned proposals are excluded from Crawler reimplementation, not declared completed.

**New verified evidence:** Pass 17 Windows/ABI/installer/soak 4/4 green. Run 46105509202 active Low 30 min / 360 samples: CPU 0.44% all cores, private bytes +74.31 MiB, GDI delta 0, SafeFile +0.401 MiB logical payload; idle Low 2 min / 24 samples: CPU 0.01%, private +0.07 MiB, GDI delta 0, zero logical writes and idle demand gate passed. The active memory growth is an investigation priority despite smoke pass; not proof of leak or leak-free operation. Passes 18–20 require own exact Windows validation. Existing hygiene script now produces a source overlap review report over tracked C# files (whole file hashes and exact normalized substantial line windows); lexical candidates are review-only, not semantic proof, and no files are removed. Review report before each subsequent code pass and use existing owner + test rather than creating duplicate service. Physical multi-monitor/DPI, installed host lifecycle, manual functional controls and long final soak remain open. No main merge or release.

### 0.30.0 — 2026-11-26: analytics (P2 of the backlog); includes the news-intelligence work below, which was planned as 0.29.0 and not released on its own

One Analytics window (Intelligence centre) over data the program already holds; no new provider, scheduler or cache except the opt-in archive. Implemented with unit tests and checked as rendered images with sample data (`--snapshot-analytics`), not manually on Windows.

| ID | Status |
|---|---|
| N07 article changes | done: headline/summary changes at one address, in the opt-in archive |
| N09 people and organisations | done as a text pattern, with evidence links |
| N11 world map, N12 heat map | done: continents shaded by publications naming one country |
| N13 relation graph | done: co-occurrence graph (up to 20 links) |
| N14 timeline, N15 trends, N19 coverage | done: bar chart per two hours, coverage list |
| N16 mosaic, N20 layouts | N16 done; N20 uses the existing Widget Studio profiles (unchanged) |
| N21 market heatmap | done |
| N22 results, N23 dividends, N29 macro | done as calendar categories, unit, period and revision from the imported JSON |
| N24 benchmark, N25 allocation, N26 volatility, N27 drawdown | done, with minimum samples and per-currency allocation |
| N28 time-weighted return | done; unavailable without a price on each trade day or with a split |
| N30 news and moves | done: coincidence in time, not cause |
| N39 offline search | done as a scan of the opt-in archive (no full-text index) |
| N01 | the topic filter is now in the intelligence centre |
| N04 | now also shows a denial reported by only some outlets |

### 0.30.0 — Chronikologio link without Opsis

- `FamilyFeedBridge`: the Crawler shows the «On this day» flow of Chronikologio when the two run as separate programs, from the small family feed file `%LocalAppData%Opsiseedssan-simera.json` (see docs/PLUGIN-FEEDS-AND-WIDGETS.md). In Opsis nothing changes (the plugin feed wins). Read-only, bounded, no new timer. Tests added. Needs the matching Chronikologio change that writes the file.

### 0.30.0 — news intelligence, source quality (P1)

- **The bar keeps its place on refresh:** the entry at the left edge is found again in the new list (`ScrollAnchor`), so new headlines or wider prices no longer jump the strip back or sideways; a category change still starts from the beginning, and urgent headlines still take over where they are seen. A strip that briefly shows a placeholder no longer forgets the position.

Scope: the P1 items of the owner's backlog, extending what exists (no second engine, cache or store). "Done" means implemented with unit tests; nothing here was manually verified on physical Windows or in a live Opsis. P2 items (N07, N09, N11-N16, N19-N30, N39) are not in this release.

| ID | Status |
|---|---|
| N01 topic folders | done in code (stable ids, filter in the matcher); no filter control in the settings page |
| N02 emerging topics | done: `EmergingTopics`, shown on the topic page |
| N03 story timeline | done: `StoryAnalysis.Timeline`, button in the story page |
| N04 conflicting reports | done: differing numbers only (`StoryAnalysis.Differences`) |
| N05 agency republication | done: `StoryAnalysis.CommonOrigins` (agency names or identical text) with `PublisherIdentity` |
| N06 corrections/retractions | existing: `FactCheckSupport.MentionsRetraction` shown in the source comparison (reviewed, unchanged) |
| N08 geographic category | done: `NewsGeo` (one unambiguous country, else unknown), shown on story rows |
| N10 local news search | done: `NewsSearch` over the news in memory, search box on the story and topic pages (no offline index: N39) |
| N17 focus mode, N18 two-column comparison | done: `FocusReaderForm` |
| N31 RSS validity | verified by tests (malformed feeds) |
| N32 source availability | existing: `Health()` and diagnostics |
| N33 inactive sources | done: `FeedActivityPolicy` (silent after 30 days without a new story, dormant after 14 days of failures, in memory) shown as a Status column in the RSS diagnostics; never switches a source off |
| N34 adaptive refresh | done: quiet sources are polled less often (`FeedRetryPolicy.QuietDelay`) |
| N35 server overload protection | existing: concurrency caps, `Retry-After`, size cap (covered by earlier tests) |
| N36 conditional requests | verified by tests (conditional request, 304) |
| N37 one Crawler cache | reviewed, unchanged: no second news cache was added |
| N38 retention limits | done for the read list (5,000 newest); other stores were already bounded (read later 300, log 200 KB) |
| N39 offline full-text search | not started (P2) |
| N40 temporary isolation of bad sources | verified: back-off cool-down with one probe after it (existing) |


### 0.28.1 — installer end-to-end findings fixed (2026-11-25)

- The installer end-to-end run on GitHub Windows runners (installer-e2e on main) installed, upgraded and uninstalled correctly, but its audits reported findings: the price-alert row made the PRICE ALERTS card wider than the page (it wraps now), the weather search buttons did the same in long translations (el, de; they wrap now), and three helper controls (alert metric, evidence filter, live priority) were not declared UI-only in the settings audit. `tools/ci-audit.ps1` now judges the report text, like the end-to-end test, and the audits pass in all 14 languages.

### Opsis 3.0 compatibility (2026-11-25)

- The plugin works with Opsis 3.0.0.3200 as well as 2.8: the host's shared plugin contract and Opsis.UI are byte-identical to the ones pinned in `libs/` (SHA-256 `514f2a3e…` and `9c50aa3b…`), the plugin DLL is still ABI 1.0.0.0, and the installer already finds the host DLLs in `lib` or `libs`. New: `opsis-permissions.json` next to the plugin DLL (network, audio, local files) which the Opsis 3.0 plugin page shows as the plugin's declared capabilities; older hosts ignore it. Test added. Not verified: a live load inside Opsis 3.0 (it would use the real user profile).

### 0.28.0 release preparation (2026-11-24)

- README (el + en) lists every capability of 0.28.0 and the Opsis 2.8 / .NET 11 compatibility; the in-app Version history and Help (14 languages) have a 0.28.0 entry; the release note states the pre-release status and what is still unverified.

### Final audit pass on the .NET 11 build (2026-11-24)

- Merged the a05ffa3 head (P1 widget studio, P2/P3 portfolio, digests, alerts, UI6) with the 0.25.0 and P3 lines. The shared ABI is the compiled `libs/OpsisNewsCrawler.Plugin.Abstractions.dll` (SHA-256 `514f2a3e…`, same bytes as the Opsis host); no parallel contract is built or shipped. Opsis.UI is the 0.6.0 build in `libs/`.
- Fixed: the UI project could not compile (`SafeFile` was internal in Core but used by the weekly-digest export); the gallery card text now breaks lines with `\n` only (it used `Environment.NewLine`, so the text carried a CR).
- Fixed: the opening-balance migration rolled back only on an exception, but `AppConfig.Save` swallows I/O failures, so a failed save looked like success. New `AppConfig.TrySave` / `TickerHost.TrySaveConfig` report the real result and the migration restores the holding when the file was not written. Test added.
- Fixed: ICS export now folds content lines at 75 octets without splitting a UTF-8 character (RFC 5545). Test added.
- Full audit additions: feed downloads (and feed discovery, article images, favicons) now use `RedirectGuardHandler`: at most 5 redirects, no https→http, and a public feed can no longer redirect to loopback, private, link-local or single-label addresses; `NetGuard` also classifies IPv4 hidden in IPv6 (IPv4-compatible, NAT64, 6to4) and 192.0.0.0/24, 198.18.0.0/15. Residual: a public name that DNS-resolves to a private address (DNS rebinding) is not blocked, because a connect-time check would break corporate proxies.
- Price rules ignore a zero or negative price (it fired "below" rules and re-armed fired ones); a new ledger transaction is rolled back when the settings file cannot be written; the market-list download no longer lets an unexpected exception out of an `async void` handler; topic watchlists normalise terms once (not per story) and ignore null terms; the M3U export refuses URLs with control characters or spaces, writes the normalised URI and caps titles.
- Requires the .NET 11 Desktop Runtime. Not verified: real Windows install/upgrade/rollback, multi-monitor/DPI, real Opsis 2.8 host load, GitHub CI.

### P2/P3 explicit legacy portfolio migration (2026-11-24)

- Existing portfolio window can move a selected holding into the transaction ledger as an explicitly confirmed opening balance at the migration timestamp, preserving quantity and average cost, without inventing historical trades. Rejects overlapping ledger positions and warns about legacy overlap; transaction editor blocks new entries for matching legacy holdings until reconciliation. No automatic merge, shared totals or new database. Windows validation deferred.


### P2/P3 cached ledger valuation and existing market tools (2026-11-24)

- Transaction view reads existing QuoteService.LatestByKey, shows native-currency market value and unrealized P/L when a matching configured instrument and explicit currency unit are available; otherwise reports unavailable. EUR Athens is supported by its configured euro symbol; ambiguous units are not inferred. Shows quote timestamp and delay, no new quote requests or FX assumptions. Existing portfolio and analysis windows linked from the transaction view rather than adding charts or another portfolio engine. No automatic migration or merging of legacy holdings. Windows validation deferred.


### P2/P3 advanced price alert safeguards (2026-11-24)

- Existing price and percentage rules support optional re-arm margin and maximum observation age. Missing/stale observations no longer re-arm fired rules. Settings reject duplicate thresholds and excess rules, and display source observation time, delayed status and change-from-open context on alerts. Existing default settings remain compatible; no new quote provider or scheduler. Regression test added, not run; Windows validation deferred.


### P2/P3 currency-safe portfolio ledger (2026-11-24)

- Existing portfolio view groups by instrument and currency; no implicit FX conversions or cross-currency sums. Shows weighted average unit cost, realized P/L, dividends, combined realized income and fees. Transaction editor allows historical local timestamps, rejects ambiguous decimal separators and DST times, validates the full corresponding ledger before saving. Ledger rejects mixed instruments/currencies, unknown actions and empty-position splits. Regression test added but not run; no live valuation or unrealized return inferred. Windows validation deferred.


### P2/P3 economic calendar filters (2026-11-24)

- Existing calendar supports country, impact, upcoming 7/30/90 days and past 30 days filters, with actual/forecast/previous fields and filtered ICS export. Related cached headlines use the existing HeadlineDedup and comparison form, not a second provider or calendar. Similarity does not prove causal links; imported entries are not live verified releases. Windows validation deferred.


### P2/P3 personalized digest exports (2026-11-24)

- Existing Intelligence center offers a digest date and all-news or enabled-watchlist scope for daily and seven-day HTML exports. Date filtering precedes existing TopicMatcher, preserving source ordering and local-only operation. Exports cover only available cached stories, not an exhaustive archive.
- Daily and weekly links share NetGuard public-URL validation; weekly export uses the existing SafeFile writer. No additional cache, scheduler, history database, mailer or background writes. Windows validation deferred.


### P2/P3 story comparison refinement (2026-11-24)

- Existing StoryExplorer caches anchor tokens per cluster during each grouping pass and bounds the comparison window to 1–72 hours. Distinct reports without URLs are not all collapsed into one solely because their URLs are empty.
- Intelligence center adds publisher-group filters and retains the displayed cluster snapshot for source comparison, avoiding reclustering on click and mismatches after refresh. Existing comparison form shows available cached RSS summaries, no new fetcher or fact-verification claims. Windows validation deferred.


### P1/P2 shared topic filtering (2026-11-24)

- Optional News widget filter uses existing Intelligence watchlists and TopicMatcher, combined with existing RSS category selection. Filters before the display limit, keeps source ordering, and shows no results if no enabled watchlist matches. Existing defaults unchanged. No separate watchlist store, network request, or scheduler. Windows verification deferred.


### P1 editorial controls and live catalogue refinement (2026-11-24)

- Existing Breaking Evidence Inspector gains source-group filters and descending priority ranking without a second scoring engine. Existing Live Video Hub supports a user-entered sample headline for offline ranking; blank retains the current breaking context. Reject duplicate or oversized catalogue entries before adding, with a 64-source limit and no new player, network request or persistent settings file. Windows validation deferred.


### Suite ownership / Chronikologio feed routing (2026-11-24)

- Fixed the On This Day widget: select the verified Chronikologio feed key `san-simera`, accepting both rich and legacy text registration, instead of picking the first unrelated rich feed. Refresh on existing PluginFeeds.Changed; unsubscribe on disposal. No second history database, calendar engine or polling service.
- Suite ownership policy: Opsis owns performance dashboard, monitor placement, shell and hosted palette; Opsis.UI owns shared controls; WeatherHub supplies hosted weather with standalone fallback; Chronikologio owns calendar/history; Media Suite owns general media processing; GearWin owns system repair and system backups. Crawler owns news/market ingestion, editorial alerts and feed presentation. Do not duplicate these services; feature-specific rollback and standalone fallbacks remain permitted. Windows validation deferred.


### P1 accessibility refinement (2026-11-24)

- Existing widgets respect Windows High Contrast colors and use a contrast-safe fallback for normal theme text; card height scales with font size and monitor DPI. Preserve selected list item during refresh; sanitize plain-text headline rows using the existing bounded sanitizer.
- Performance Dashboard and monitor placement remain Opsis host responsibilities, not new Crawler screens. Windows validation deferred; this is source-only development.


### P1 weather cards and widget lifetime refinement (2026-11-24)

- Optional Weather cards in the existing Widget Studio; Weather & Hazards preset selects them. Reuses existing weather snapshot and gallery controls, without extra network calls, ABI changes or new widgets. Cards show bounded plain text, optional source and reported time; no inferred forecast.
- Stop widget timer when its handle is destroyed, clear pending refresh flag and size list rows for the selected text font. Source-only implementation; Windows CI deferred, not release certification.


### P0 compatibility and failure-safety implementation (24/11/2026)

Code is committed in Crawler draft PR #8 and companion Opsis 2.8 host draft PR #11. **This is not a validated or published installer.** Windows Crawler and host CI gates must pass before release; physical GPU/multi-monitor/DPI/UAC/long-soak verification has not occurred.

- Weather: optional host cache via Opsis WeatherHub for configured cities, validation of freshness/schema, no duplicate cache write on valid host readings, fallback to standalone weather.
- Safe Mode and shell: prohibit late plugin starts in Safe Mode; optional host callback changes Taskbar placement to a temporary non-reserving position when DeskStrip is active or compatibility review is required. Live DeskStrip changes notify Crawler; persistent settings are unchanged.
- Idle/resource safety: idempotent Start/Stop, weather-session cancellation and suppression of stale retries, one bounded worker for SuiteEventHub emissions so slow observers cannot block ticker drawing.
- Installer: refuse integrated setup when Opsis host's Local\Opsis.SingleInstance mutex is held, or when ABI/UI6/installed Chronikologio contract DLLs differ. Back up previous plugin folder before copying.
- Recovery: explicit SHA-checked rollback of one completed plugin snapshot; never silently overwrite the Opsis host or another plugin.
- CI release gates: net11 build, pinned binary contracts, actual Opsis plugin loader smoke for Crawler AND Chronikologio, installer E2E and mismatch/refusal tests, and repository hygiene.
- Manual release gates: graphics card, multimonitor and 100/150/200% DPI, UAC/SmartScreen, and multi-day CPU/GDI/SSD soak. Plugin-local rollback does not imply atomic multi-app rollback.

### P1 / News Widget Studio + Breaking transparency (24/11/2026, draft)

- **Financial Desk market cards:** The existing `crawler-markets` widget now offers an opt-in `market-cards` layout using the existing `QuoteService`'s `NewsItem`s (symbol/instrument, value, existing daily/delayed-price indication, movement arrow and optionally last *reported* timestamp). Non-navigable quotes render as accessible **static text** rather than disabled/clickable buttons; no new market API, quote fetcher or trading action. Financial Desk preset selects this layout.
- **Manually selected News RSS category:** One `NewsCategoryId` property inside the existing widget profile allows any existing user-configured source category, including `Greece`/`International`. No GPS, IP or content-based geolocation. IDs are normalized, removed categories fall back to the active category, and non-News widgets cannot request another RSS category. News widgets reuse `extraNewsProvider`, shared cache and existing visible-widget UI timer with a minimum two-minute request gap; no polling when hidden, no second RSS engine or standalone service.
- **Cross-app event integrity:** A category-only UI refresh now uses a local `NewsWidgetUpdated` callback, **not** an invented `SuiteEventKind.News` event that could appear as a false headline in Chronikologio/Opsis. Hidden/disposed WinForms widget handles unregister. RSS HTML parser timeout is handled safely.
- **New regression tests:** `P1NewsCategoryTests`, market-card assertions in `P1NewsroomGalleryTests`, source-category validation in `P1WidgetStudioTests` and preset-kind checks; CI still must execute them on Windows. This work remains in draft PR #9, built on unmerged P0 PR #8.


- **Newsroom Gallery (opt-in):** new settings layout for existing `crawler-news`, `crawler-breaking` and `crawler-history` widgets. Category/Breaking text cards include bounded plain-text headlines, excerpts, publisher, optional publication time and count of related *reports* (not independent fact verification). No remote image fetching, new browser, background network timer or duplicated Opsis widget host.
- **Smart Color Sync:** per-widget opt-in accent from Opsis' existing host palette, or original Crawler theme by default; live event-driven updates only on color change, no wallpaper scraping, no extra scheduler; accessible 4.5:1 caption contrast and fallback header text.
- **Accessibility + multi-monitor DPI:** user-adjustable text size 80–160% for every existing widget, 100/150/200/400% DPI card-height scaling and live monitor DPI-change handling. A single owned Font per panel is changed only when scale changes, disposed after child controls; no continuous GDI churn.
- **Ready-made UI presets:** one-click settings-only `Newsroom`, `Financial Desk`, `Weather & Hazards`, `Greece Today`, `Easy Read` (135% font). No config files beyond existing Crawler settings, layout copies, registry changes or duplicate application/plugin modules. Per-widget reset preserves prior 100% font/headline defaults.
- **Performance and safety:** cards are refreshed only when their bounded in-memory signature changes; theme-only updates redraw existing controls. Existing original Breaking widget remains unchanged until Gallery mode is explicitly selected. RSS HTML is stripped to safe plain text, metadata is bounded, click targets reuse public-HTTP URL guard and queued UI updates remain coalesced. Gallery tests cover source sanitization, public-information provenance, accessibility, contrast, DPI, templates and default migration.


- The **same five** Opsis widget keys are reused (news, markets, weather, breaking, on-this-day). No second widget host, tray, wallpaper renderer or new ABI entry point.
- New `P1 · Widget Studio` page with per-widget layouts (`headlines` or `context`), maximum items (3–30), and optional source/time labels. Existing display is the default. Profiles are validated during config load/import, persisted with the current config (not a new file), and can be individually reset with the normal Opsis.UI flat card affordance.
- Existing `CrawlerWidgetPanel` adopts the stored profile and accessible list names/selected descriptions, with single-scheduled refresh from SuiteEventHub instead of a backlog of repeated UI-thread callbacks. It uses the existing Opsis/UI6 theme tokens and keeps invisible widget timers stopped.
- Breaking settings include a read-only **Evidence Inspector**, ranking the latest stories using the existing `BreakingEngine.Assess` results. It displays source-group counts and full positive/negative reasons, explicitly disclaims that score 0–100 is not a truth probability or fact-check. Assessment work is reused (no second scoring pass or network access).
- Added `P1WidgetStudioTests` for migration/defaults, bad config clamping, title formatting, context metadata and multiline injection. Existing widget ABI tests still require exactly five widgets.
- **P1 Smart Breaking Live Video Studio:** the existing user-supplied stream editor now edits/retains per-stream priority, region and event keywords (previously lost by settings-copy). Provides **offline** read-only ranked top-three preview using existing LiveVideoPolicy. No stream starts automatically. Invalid/massive URL or metadata entries are bounded and unsafe schemes rejected.
- Live Video and widget accessibility regression tests added; accessibility metadata is capped at 512 characters and malformed newline-heavy source labels are sanitized. Historical-year widget cannot display meaningless current publication timestamps.

- Companion Opsis P0 PR #11 and P0 Crawler PR #8 remain draft; P1 is a separate draft branch based on P0. All Windows CI and real host load checks must pass before either is merged.

## 0.28.0 — .NET 11 / Opsis 2.8 P0 development (2026-11-24, candidate)

> Product version remains **0.28.0**. These entries document work in draft PRs, not a stable published release. See [PR #7](https://github.com/gs-applabs/OpsisNewsCrawler/pull/7) (.NET 11 migration) and [PR #8](https://github.com/gs-applabs/OpsisNewsCrawler/pull/8) (P0 host integration).

- **Toolchain / host:** `net11.0-windows`, identical `Opsis.UI.dll` as Opsis `release/2.8.0.2510` (UI file version 0.6.0.0, assembly 0.1.0.0); Crawler plugin and shared contract AssemblyVersion/FileVersion 1.0.0.0.
- **P0 host context and theme:** versioned, in-memory language/theme/performance-tier snapshot; Opsis owns its process-global UI6 palette, while standalone owns its own palette. Host callbacks avoid creating the hidden ticker before `Start`.
- **P0 lifecycle:** idempotent `Start/Stop`, delayed first-update guard and no manual refresh while stopped; mutex is released on a failed start. Unit tests cover host-context revision and invalid locale/tier.
- **P0 installer / safety:** Inno integrated mode checks ABI and compares SHA-256 of both shared contract and Opsis.UI against the host before copying plugin files; standalone mode is unaffected. The `tools/verify-opsis-host-p0.ps1` read-only script checks an installed Opsis host, Crawler and optional Chronikologio.
- **P0 contract ownership:** the exact `lib/OpsisNewsCrawler.Plugin.Abstractions.dll` from Opsis 2.8.0.2510 (Git blob `7beb06349daef31ae4c80f2a47a32c7477f1e50d`) is pinned in `libs/` and referenced directly by App/Windows/Plugin/Tests. The similarly named Crawler source project is a **source mirror**, never the deployed artifact. Opsis optional `IPluginHostSettingsAware` now pushes UI scale/theme/tier/language without breaking ABI 1.0.0.0.
- **Old image/archive cleanup:** removed 28 screenshots no longer linked by the current README/guide/history (1,671,239 bytes), one superseded 0.14.3 icon (126,025 bytes) and an empty secondary CHANGELOG; kept all screenshots directly referenced by README and all runtime assets. Old source images are recoverable in Git history.
- **Generated output retention:** `tools/prune-generated-releases.ps1` runs only after a successful installer/package build, keeping `release/0.28.0-assets` and current-version portable/setup files while removing only strict-name older generated packages from `release/` and `Output/`. Default manual invocation is dry-run; no deletion of GitHub releases, source, user settings or backups. Windows CI checks dry-run and safe pruning in temporary directories.
- **Repository hygiene automation:** `tools/ci-hygiene.ps1` refuses reintroduced old progress docs, multiple historical release notes, generated installers committed to Git, or missing canonical contract DLLs.
- **CI:** Windows build, plugin ABI, real Opsis 2.8 loader, and installer E2E are release gates. **Do not merge/publish until current-head green CI and real desktop regression testing.** Host + Chronikologio must be upgraded together; real shared-weather + DeskStrip/Taskbar/Safe Mode coordination is implemented in companion Opsis draft PR #11 and Crawler draft PR #8 (not yet CI certified) to the exact shared contract DLL.
- **Remaining P0:** host-provided weather handoff (no ABI 1.0 callback today); explicit Taskbar/DeskStrip ownership; safe-mode and Windows-update handshake; coordinated multi-app rollback; cross-process idle/SSD/GPU and 100/150/200% DPI testing. No claim of completion for these components.

## Consolidated historical progress and release-note archive (2026-10—2026-11)

**Repository housekeeping policy (as of 2026-11-24):** this is the single chronological development journal. Keep the **latest** release document (`docs/releases/RELEASE-0.28.0.md`), source-code instructions (`CLAUDE.md`), stable technical specifications (security, providers, breaking, plugin, coexistence, performance, etc.), tests and licensing. Do not create separate dated HANDOFF/TASKS/P0/P2/review Markdown progress files for every session. Add future progress under the current-version heading here. Keep an older binary or ZIP only if a release/rollback policy explicitly requires it; deleting a tracked documentation file does **not** rewrite Git history or delete previous GitHub releases.

### Previous release milestones (summarized from superseded `docs/releases/RELEASE-*.md`)

| Version | Historical milestones (already described in earlier entries above/below) |
|---|---|
| 0.15.0 | Welcome guide, Opsis family status/update integration, alert/tray icon evolution. |
| 0.16.0–0.16.2 | Global weather locations, natural hazards from USGS/EMSC/GDACS/EONET, disaster cards, per-bar scroll speeds, source safeguards, update signing/checksum limits. |
| 0.17.0 | First Opsis.UI shared controls and focus/DPI/RTL improvements. |
| 0.18.0–0.18.8 | Hazard maps and event details, taskbar transparency and integrated mode, settings toggle/reset behaviour, single instance/mutex, legacy per-user install cleanup and auto-save settings. The older tray animation assumptions are superseded by subsequent versions. |
| 0.19.0–0.19.2 | Hardware performance tiers, installer migration fixes, static tray icon and scroll-focus bug fixes. |
| 0.20.0–0.20.3 | Evidence-weighted breaking news with user-adjustable sensitivity; plugin rich feed/widget interfaces, encoding fixes and safer updater/version hygiene. |
| 0.22.2 | Taskbar flicker fix and avoidance of repeated shell Z-order/backdrop reassignment; real multi-monitor and Windows-build matrix validation still required. |
| 0.24.0–0.24.1 | Rich metadata feeds, family catalogue, optional MET Norway fallback and opt-in approximate location. |
| 0.28.0 P0–P3 | RSS safety, SSD/idle reduction, Live TV, five widgets, watchlists, merged timeline, daily/weekly offline HTML digests, market tools, economic calendar and ABI 1.0.0.0 staged for coordinated Opsis 2.8 delivery. |

### Historical progress file dispositions

| Former file | Important decisions retained / current handling |
|---|---|
| `docs/HANDOFF.md` / `docs/TASKS.md` | Historical R/N/O requirement and session-by-session checklists (Oct 2026) were superseded by implementation, `CHANGELOG.md` and current tests. Preserved exact source in Git at commit `6d4fb3609d8ae59ada6acd8384f94789c7aad83d`; do not treat old ✅ or unchecked boxes as current QA results. |
| `docs/PLAN-INTAKE.md` | 2026-11-10 prioritization, staged regional/weather expansion, taskbar-flicker reproduction before changes and high-contrast/automatic text-colour requirements. Continue unresolved priorities under current P0/P1/P2 sections, not an old 2.4.x contract plan. |
| `CHANGELOG.md (historical review section)` / `docs/INSTRUCTIONS-REVIEW.md` | Historical UX and security audit: source health, title dedup, accessible ticker names, DPI/RTL, taskbar overlay, full-text contrast, user-provider permissions. Some were implemented later; pending verification remains as current work, never promoted to “passed” without a test run. |
| `docs/P0-IMPLEMENTATION-2026-11-23.md` | Early P0 RSS concurrency/size caps, backoff, reduced disk writes, GDI, timers, cancellation, async rich metadata; originally on 0.24.1 + ABI 0.8, now superseded by 0.28.0 and ABI 1.0.0.0. Reconfirm with current tests. |
| `docs/P2-COMPATIBILITY-AND-RELEASE.md` | Requires coordinated Opsis/Chronikologio/Crawler contract build, fresh/upgrade/rollback installer E2E, DPI, soak and signature caveats. SHA-256 detects integrity, not publisher authenticity. |
| `docs/NET11-OPSIS-280-COMPAT.md` / `docs/P0-OPSIS-28-HOST-INTEGRATION.md` | Net11 runtime, UI6 parity, actual host loader tests, host-context and single-instance guards, data-only ABI preflight and installer hash denial moved into the current 0.28.0 development heading above. |
| Older `docs/releases/RELEASE-*.md` except 0.28.0 | Superseded individual release notes replaced by milestone table and original `CHANGELOG.md` entries. |

**Provenance:** the full pre-consolidation text of these superseded files remains accessible in Git history at [the snapshot commit](https://github.com/gs-applabs/OpsisNewsCrawler/tree/6d4fb3609d8ae59ada6acd8384f94789c7aad83d/docs). This archive is a historical summary, not a claim that old releases or CI jobs were certified today.


## 0.28.0 — 2026-11-23
- **Version alignment:** standalone application, Core, Windows UI, plugin, installer and tests upgraded to product version 0.28.0. Crawler plugin assembly and file version pinned at 1.0.0.0; shared host contract was initially 0.8.0.0 in this staging line; the later P3 coordinated rollout uses 1.0.0.0 (new contract members require synchronized DLL rollout).
- **P0 reliability:** RSS concurrency, bounded downloads, retry/backoff, cache write reduction, graceful shutdown, GDI measurement protection, refresh scheduler, rich plugin feed metadata and health diagnostics.
- **P1 interaction:** Live Video Hub and channel selection, explainable breaking scores and publisher-group independence, optional Opsis desktop widgets, suite events, DPI, keyboard focus, smart contrast, regional power/metered network behavior.
- **P2 local research:** topic watchlists, story source explorer, local multi-app timeline, daily offline HTML digest (print to PDF via browser), optional portfolio trade ledger, price-percent alerts, and unified Opsis-style insights center.
- **Release validation:** Windows build/tests, settings audits and an installer/portable/source workflow with hashes and fresh/update-helper installation scenarios. Physical multi-monitor/GPU soak and host binary compatibility are still necessary before wide deployment.

The complete history (all versions, in Greek and English) is also inside the program: Settings → Information → History.
Detailed notes per release: `docs/releases/RELEASE-<version>.md` and the GitHub releases.

## 0.24.1 — 2026-11-18
- **Security and housekeeping.** CI workflows run with a read-only token (`permissions: contents: read`); the Leaflet 1.9.4 files on the map pages carry SRI hashes and `crossorigin`; the GitHub account was renamed to `gs-applabs` (URLs, RepositoryUrl, Company, Publisher, Copyright, User-Agent, README, installer, update URLs) and the trusted-URL checks of the update and trust code accept both the new and the old name; consistency tests. New `docs/INSTRUCTIONS-REVIEW.md` (which coordinator instruction items apply to the Crawler, with status). The e2e script waits for the performance tier line instead of a fixed sleep.
- **Second weather source: MET Norway** (free, no key, worldwide, CC BY 4.0). Open-Meteo stays the first source (one request for all places); the places it does not answer for (or all of them when it is down) are asked from MET Norway, at most 8 per refresh, with an identifying User-Agent, coordinates rounded to 2 decimals, no new request before `Expires` and `If-Modified-Since` for repeats. Codes are mapped to the same icons and intensities; day or night comes from the position of the sun (no network). 24 tests (mock server, offline, bad JSON, expiry, symbols, sun).
- **Opt-in "Add my approximate location"** (Settings > Weather > any place on Earth): asks Windows once after a confirmation, reduced accuracy, rounded to about 1 km; only the rounded point is stored (as a place of the list) and sent to the weather provider over HTTPS. 14 languages. NOT VERIFIED on a real PC: the permission prompt, a refusal, and Location services switched off.
- The Windows projects now target `net10.0-windows10.0.19041.0` (needed for the Windows Location API); the build scripts follow the new output folder.

## 0.24.0 — 2026-11-11
- **Rich plugin feeds (CR-001..CR-004, additive; contract assembly version stays 0.8.0.0).** New `PluginRichFeedItem` (EntryId, Text, Url, Kind, Summary, ImageId, CountryCode, LanguageCode, HistoricalYear, DetailId, Priority), `PluginRichFeed` and `PluginFeeds.RegisterRich / FindRich / AllRich`; the old `Register` / `PluginFeedItem` are untouched, so old plugins keep working and a plugin can fall back to a text feed on an older host. The crawler maps rich lines to the new `NewsItemKind.Calendar` (key = EntryId, summary on the preview card, snapshot time), without news filters and never as urgent news; deterministic order (importance or year), no duplicates, the user's country and language filter, most lines per flow, a per-day cache. Settings: Sources > History flow > "Lines of the flows". 14 languages. Details: `docs/PLUGIN-FEEDS-AND-WIDGETS.md`. Not done: the SHA comparison of the three copies of the contract DLL (needs the other repositories).
- **Family window: Opsis, News Crawler, GearWin, Kombos and Opsis Media Suite.** The window and its offline list show the apps of the shared catalogue (`apps`); the live address now points to `main`; unknown fields in the catalogue are ignored. 3 tests.
- **Installer follows the Windows theme** (`WizardStyle=modern dynamic`, checked once when Setup starts): a deeper dark version of the tall picture (`WizardImageFileDynamicDark`), a small PNG with a transparent background for both themes, a dark top colour for the picture area. Read from the Inno Setup 7 help; the exact steps for the other apps are in `INSTALLER-DARK-THEME.md` (shared notes folder). `tools/installer-theme-shots.ps1` and the job `wizard-shots` of `installer-e2e.yml` take pictures of the first wizard pages in both themes on a runner. NOT VERIFIED: the real wizard in the dark theme (the installer is never run on this PC; the compile and a mock-up of the pictures were checked), and the job has not run (needs a push). The silent end-to-end test is unaffected.
- **Automatic text colour reacts faster**: when a sample disagrees with the chosen colour the bar looks again after one second instead of waiting for the next slow look (tested on this PC with a white and then a black window behind a 40 % transparent bar: dark text over white, light text about 10 s after the background went black).

## 0.23.0 — 2026-11-11
- **Weather by continent and country** (Settings > Weather flow, new card): continent (Europe first), country, then the main cities with a check box each; a ticked city joins the weather list like a place found by name (up to the 60 places the list holds). 101 countries and 219 cities (all European countries with 2-8 cities each, the main countries of the other continents with their capital and the largest cities; Greek names for Europe and for every country). `Core/WorldPlaces.cs`. Greece keeps its own list. Coordinates are city centres from memory of the geography to 2-3 decimals; tests check ids, ranges, duplicates and a few capitals, they do not check every coordinate.
- **News by continent and country** (Settings > News flow, new section): 43 open feeds of national broadcasters and major newspapers in 35 places, added to the selected category (one feed or all feeds of the country). Every address was fetched on 2026-11-11 (HTTP 200 and at least 3 items); 12 candidates that failed (403, 404, time-out, rate limit) are not in the list. `Core/WorldFeeds.cs`. Feeds can change or disappear; the existing Test button checks any of them.
- **Markets**: new catalogue group "Indices of more countries" with 22 national stock indices (Austria, Belgium, Denmark, Finland, Norway, Sweden, Portugal, Poland, Ireland, Turkey, Israel, Saudi Arabia, Indonesia, Malaysia, Singapore, Thailand, Taiwan, India, Mexico, China CSI 300, New Zealand, Egypt), each checked against the Yahoo chart service on 2026-11-11; the country is in the name, so the search box finds them by country.
- **Weather provider comparison for the owner** in `docs/WEATHER-PROVIDERS.md`: terms of Open-Meteo, MET Norway, NWS, OpenWeather and WeatherAPI.com read on 2026-11-11, what was not checked (accuracy), and three decisions needed. No provider was changed and the opt-in location feature is not built.
- 14 languages for the new texts; 11 tests.

## 0.22.2 — 2026-11-11
- **Replaces the fix of 0.22.1, which was wrong.** 0.22.1 (published) made the "Like the taskbar" mode use the transparent-gradient material to show the exact colour of the taskbar. Tested on a real taskbar this turned the bar light blue (178,200,216) instead of the taskbar's 38,38,21, and its flicker fix still put the bar back on top about every 1.4 s. Use 0.22.2.
- **The bar inside the taskbar no longer fights with the shell** (WIN-001, §0Β.7). Measured on Windows 11 with a real taskbar, the tray overflow window opened with the triangle button while the bar was sampled every 30 ms: a tiny always-on-top shell helper window (`ThumbnailDeviceHelperWnd`) always lies above everything and puts itself back, so the bar put itself back on top about every 1.4 s and set its backdrop (blur / acrylic accent policy), redrew and re-placed itself each time; setting the backdrop and the z-order again makes the desktop window manager recompose the bar. `Core/TaskbarMaintenance.cs` now decides: nothing while a shell flyout (tray overflow, notification centre ...) has the focus; the z-order only when a visible always-on-top window of real size that overlaps the bar lies above it (the taskbar itself after the overflow closed, looked at every ~0.4 s); the look only when the taskbar's style changed, and every 30-90 s as a recovery after an Explorer restart; the placement is a cheap guarded check. In a 30 s run with the overflow window opened and closed the bar was put back on top once (by the taskbar) and the look was applied once (at the start); `crawler.log` says when and by which window. Sampling of the bar background: the old 0.21.0 showed 14 samples more than 6 luma off in one of two runs, the new code none or one in five runs; the background is dark and the old behaviour intermittent, so this is evidence and not proof. Tests for the policy.
- **"Like the taskbar" shows the taskbar's own colour**: measured with the bar on and off: bare taskbar 38,38,21; with the bar (blur or acrylic, no tint) 39,39,22 (one unit of 255); the transparent-gradient material gives a light blue (178,200,216) and "disabled" gives black. This mode therefore always uses blur, whatever material is chosen for the other colour modes (the material choice is greyed out for it).

## 0.22.1 — 2026-11-11
- **The bar inside the taskbar no longer flickers** (WIN-001, §0Β.7). Cause found in the code: every ~1-3 s the bar put itself on top of the z-order, set its backdrop (blur / acrylic accent policy) again, redrew and re-placed itself. Setting the backdrop and the z-order again makes the desktop window manager recompose the bar (the flash when the strip refreshes), and putting itself above the tray overflow window while the user used it fought with the shell. `Core/TaskbarMaintenance.cs` now decides: nothing while a shell flyout (tray overflow, notification centre ...) has the focus, the z-order only when a visible always-on-top window really lies above the bar, the look only when the taskbar's style changed (registry values of the personalisation) and, as a recovery after an Explorer restart, every 30-90 s; the placement stays a cheap guarded check. Tests for the policy. NOT VERIFIED on a real taskbar (the flicker could not be reproduced here; the cause is from the code and the Windows behaviour).
- **"Like the taskbar" (completely clear) shows exactly the taskbar's colour**: the bar used blur or acrylic with no tint, which still blurs and shifts the colour. This mode now uses no material at all (state 2, no tint); the material choice is greyed out in the settings for it and applies to the other colour modes. NOT VERIFIED visually on Windows 11 with a real taskbar.
- Test fix: a plugin registering a feed while the host is still being built no longer raises an error.

## 0.22.0 — 2026-11-11
- **Automatic text colour on transparent bars** (Settings > Look > "Text colour on transparent bars": Automatic (default) / Fixed). When a bar is see-through (theme opacity below 98 % or a blur / acrylic background) the text turns light or dark by the luminance behind the bar (WCAG relative luminance; 4.5:1 or better at every grey level in the tests). `BackdropSampler` copies the bar's screen area once and takes the median of a sparse pixel grid (text and icons do not move a median); it runs only after a change (position, theme, wallpaper, display; 0.5 s debounce) and, as the only periodic check, every 15 s while the bar is shown: never per frame. `ContrastChooser` has a dead band (luminance 0.14-0.23) and needs two agreeing samples, so a background near the limit does not make the text blink; colours change smoothly over about 0.25 s. A chosen bar colour, the taskbar's own text colour, the breaking red and Windows High Contrast keep their colours. Option "Soft shadow behind the text". Files: `Core/ContrastText.cs`, `Windows/BackdropSampler.cs`.
- **Scroll speed no longer depends on how busy the computer is.** The time step was cut at 0.1 s, so when the interface stalled for longer the strip lost the rest and ran slower (more open windows, slower strip). `Core/ScrollStepper.cs` moves speed x real time (one stall is limited to 0.75 s so waking from sleep does not throw the strip ahead); tests simulate late and uneven ticks. Measured on this PC (screenshots of the strip, speed setting 120 px/s): 120 px/s idle and 120-123 px/s with six CPU-burning processes, for the old 0.21.0 and for the new build alike, so the slowdown could NOT be reproduced here with CPU load; the cap is a real defect for stalls longer than 0.1 s (tests), but what the user saw with open windows may also be the setting "Pause when another window is in front".
- **Performance of the strip**: the entries to draw and the entry under the mouse are found by binary search (a test compares it with the old walk at many offsets), text widths are cached (bounded), the edge-fade ramp is computed once, one toast timer instead of a new one per message, the favicon cache is bounded (200 sources).
- **Update path audited end to end; two real faults fixed.** (1) `installer-e2e` from-per-user FAILED on 0.21.0 ("An earlier per-user copy ... could not be removed"): the setup ended the old running program with a PowerShell that asked for each process path, and a 32-bit PowerShell cannot read the path of a 64-bit process (checked here: empty path), so nothing was ended and the folder stayed locked. The installer now ends it with `taskkill` (no script engine) and writes every step to the Inno log. (2) The update helper was the installed program itself: the setup replaces those very files, so a running helper is a locked file the installer tries to close. The helper now runs from a copy in `%LocalAppData%\OpsisNewsCrawler\update\helper` (`UpdateHelper.PrepareCopy`). The release asset choice (`OpsisNewsCrawler-Setup.exe`, GitHub's `sha256:` digest, github.com only) was checked against the real JSON of release 0.21.0 and the existing parser tests. `installer-e2e` now (a) runs from-latest with the old machine-wide program RUNNING and passes `/CLOSEAPPLICATIONS` like the program does, and (b) has a new scenario `update-helper`: the helper copy waits for the old program, checks the SHA-256, runs the setup elevated, writes `last-update.log` and opens the program again. Not run yet (needs a push); NOT VERIFIED: the UAC prompt, hosted inside Opsis (no helper copy is found there, the setup is started directly and closes Opsis).

## 0.21.0 — 2026-11-11
- **Font, text size and bar height for every bar** (Settings > Look > "Text and size of the bars"): main bar, bar inside the taskbar, desktop bar and the bars of the other monitors each have a font (any installed font; empty = Segoe UI), a text size of 60-160 % of the normal size for the bar height, and, for the main bar and the monitor bars, an optional fixed height (24-200 px; automatic = 42). The bar inside the taskbar keeps the height of the taskbar and the desktop bar keeps its own height setting (Bars page). Stored in `AppConfig.*FontFamily / *FontPercent / MainBarHeight / MonitorBarHeight`; applied in `TickerHost.ApplyTextAndSize`, drawn by `TickerCanvas.SetTextStyle`. 14 languages. Queued next: automatic text colour on transparent bars (with the taskbar transparency work).

## 0.20.4 — 2026-11-11
- **New page Sources > History flow.** It lists the text flows that plugins register (`PluginFeeds.All()`, for example `san-simera` "On this day"), a switch for each (`AppConfig.DisabledPluginFeeds`; a switched-off flow shows nothing in any bar), a preview of the flow's lines (the plugin fills its flow a few seconds after it starts: "Loading..." and it asks again every 3 s, at most 10 times, and whenever `PluginFeeds.Changed` is raised), which bars show it, and a button that puts it in the right half of the main bar (slot `feed:<key>`). The bar content choosers are refreshed when a feed appears. No contract change (0.8.0.0), no API of Opsis 2.6.0. 14 languages.

## 0.20.3 — 2026-11-04
- **Release hygiene.** `Directory.Build.props`: deterministic, path-mapped builds (`/src/`), no symbol files, so program files and the portable zip carry no local folder, build-agent folder, user name or e-mail address; the committed `libs/Opsis.UI.dll` was rebuilt the same way (it carried a build path). Tracked docs and tests no longer name local folders. New tests `ReleaseHygieneTests` scan the built files, the committed binaries, the newest portable zip and every tracked text file.
- **Same publisher everywhere** (`giorstergiopoulos-design`): Company / Product / Description / Copyright / repository / MIT in every exe and dll, and `AppPublisher`, URLs and `VersionInfo*` in the installer; tests read the version information.
- **Inno Setup 7**: the script refuses older compilers (`#if Ver < EncodeVer(7,0,0)`); `tools/ci-install-inno.ps1` tries winget (`JRSoftware.InnoSetup` 7), otherwise the CI build continues with a visible warning and `CiAllowOlderInno` (NOT VERIFIED on a runner).
- **The updater starts no hidden PowerShell.** The helper is the program itself (`OpsisNewsCrawler.exe --apply-update`): waits for the old process, checks the SHA-256 again, runs the setup elevated, logs the result and reopens the program. The Authenticode check of the WebView2 installer uses WinVerifyTrust instead of PowerShell. A test fails if a source file contains `ExecutionPolicy`, `-WindowStyle` or `powershell.exe`.
- **Licence**: `LICENSE` is the standard MIT text (test), `PackageLicenseExpression` MIT; explained in the README.

## 0.20.2 — 2026-11-04
- **Fix: garbled text in the Opsis tray submenu.** The entries "Welcome guide" and "The Opsis family" of the News Crawler submenu in Opsis' tray menu showed unreadable symbols instead of the dash and the Greek words. The two strings in `OpsisNewsCrawlerPlugin.cs` had been saved double-encoded since 0.15.0 (UTF-8 bytes read as the Greek Windows code page cp1253 and written back as UTF-8; the result is valid UTF-8, so it compiled and no test noticed). Corrected.
- **Hosted in Opsis, the tray submenu no longer offers the welcome guide and the Opsis family window** (Opsis provides them once itself); the standalone program keeps them. Test `TrayMenuTests`.
- **New test `EncodingHygieneTests`**: scans every .cs / .json / .iss / .md / .ps1 / .yml / .csproj / .bat / .txt file of the repository for double-encoded text (round trip through cp1253 / cp1252, plus the signature of lossy damage). Nothing else was found.
- **How it got in (most likely)**: a script that opened the file with the system default encoding. On this PC that is cp1253 for Python `open()` without `encoding=` and for PowerShell 5.1 `Get-Content` / `Set-Content` without `-Encoding UTF8`. 0.15.0 also had to repair the language files of 0.14.7 damaged the same way. Rule added to `CLAUDE.md`: scripts that edit files always name the encoding.

## 0.20.1 — 2026-11-04
- **Plugin contract extended (optional, assembly version stays 0.8.0.0):** `PluginWidget`, `IPluginWidgetProvider`, `PluginFeedItem`, `PluginFeed`, `PluginFeeds`. A plugin can register text feeds that the user chooses as the content of a bar (Settings > Bars; spec `feed:<key>`, `SlotKind.Feed`) and offer widgets for the Opsis desktop. Needed by the "San simera" plugin: an old contract DLL without these types made Opsis 2.4.2 fail to load it ("Could not load type IPluginWidgetProvider").
- New test project `tests/OpsisNewsCrawler.Plugin.Tests`: loads the plugin's own copy of the contract in a separate load context and compares every public signature with ours. Details: `docs/PLUGIN-FEEDS-AND-WIDGETS.md`.

## 0.20.0 — 2026-11-03
- **Smart detection of real breaking news.** The bar no longer turns red because one headline contains a word like "BREAKING". `Core/BreakingEngine.cs` scores every story from many signals: confirmation by independent publishers inside a short window (headlines are grouped into stories by word overlap, in any language; the publishers folded away by the near-duplicate removal still count), speed (a burst in the last 10 minutes), freshness (minutes, not hours), reliability of the source (agencies, official bodies), objective disaster data from the existing hazards feed (magnitude, alert level, the same kind and place), and a small weight for urgent words and for the user's own extra words. Negative filters: opinion / analysis / interview / lists, sports and showbiz hyperbole, past events and anniversaries, announcements of future events, clickbait, questions. A headline with one of those never passes on the strength of other signals.
- **Sensitivity** (Strict / Normal / Sensitive = threshold 72 / 58 / 42 of 100) in Settings > Breaking news; the old keyword box is now "Extra words I care about" (the built-in urgent words in 14 languages are no longer listed).
- **The reason is shown** on the preview card ("Why: 3 sources in 4 min · official or agency source").
- **The program learns locally** (no cloud): right-click an urgent headline > *This is not breaking news* (the story is not flagged again and its source weighs less, up to -20), *Mute this source*, *Mute this topic*; saved in `%AppData%\OpsisNewsCrawlerreaking-feedback.json`; *Forget my choices* in the settings clears it. Sound, red bar and live-video link work only when the threshold is passed (unchanged functions).
- **Tests**: a labelled corpus of 65 cases (real and false alarms in Greek, English, German, French, Spanish, Italian, Portuguese, Russian, Turkish, Japanese, Korean, Chinese, Arabic, Hindi) with precision / recall asserted (Normal: precision 100 %, recall >= 85 %; Strict raises no false alarm); regression test that a keyword without confirmation is never breaking; a time-based burst simulation; feedback tests; a cost test (1000 headlines). CI prints the numbers in the job summary. 14 languages for the new texts.
- Opsis.UI updated to the latest version (focus ring room).
- Details: `docs/BREAKING-NEWS.md`.

## 0.19.2 — 2026-11-03
- **The notification-area icon is still.** It no longer moves; it keeps showing the live weather symbol and the highest alert (drawn again when they change) and the tooltip says it in words. The switch "Animated icon in the notification area" is gone from the settings (the settings window keeps its animated title-bar icon).
- **Fix: "auto scroll up".** A scrolling page of the settings jumped when a control at its bottom got the focus (found by the new `--audit-scroll`: 1 of 66 checks moved the page by 400 px), and a live page can snap back to the top when its content changes. All scrolling pages of the settings and the list of the family window now keep their place (`StableScrollPanel` of Opsis.UI 0.2.2 / `StableFlowPanel`); the audit reports 0 of 66 moved. `tools/ci-audit.ps1` runs it with the other audits.
- Tests: Opsis.UI 47 (scroll position kept after layout changes, no jump on focus, padded pages); Crawler 448.

## 0.19.1 — 2026-11-03
- **Fix (real migration bug): the setup never removed an older per-user installation.** The setup looked for the per-user uninstall entry under a key written with two opening braces (a typo: `{{` is the escape of `[Setup]` values, not of Pascal strings), so it never found it, and nothing of the removal of 0.18.6 ever ran. Found by the new installer end-to-end test on a clean machine (old per-user 0.17.0 with its program running → new setup: two copies, the entry, the folder, the Start menu folder and the start-up value of the old one were all still there). Now the key is the one of the program (`InstallMigration.UninstallKey`) and three tests compare the Pascal constants with the program's.
- **Fix: a start-up entry was left after an uninstall.** When the user chose "Start with Windows" the program wrote its own per-user value, and the uninstaller did not know it: Windows then tried to start a program that no longer exists. The uninstaller now removes the start-up value (HKCU and HKLM).
- 3 new tests; the workflow `installer-e2e` found both.

## 0.19.0 — 2026-11-03
- **Performance tiers (Low / Balanced / High)**: the program detects the PC (logical processors, memory, a real graphics adapter, battery and battery saver) and adapts: scroll step, taskbar polling, splash animations, the tray icon animation and the refresh intervals. Settings > General > *Performance*: Automatic / Low / Balanced / High, with what was detected and why. Down is immediate, up needs two equal readings (about 2 minutes), so a PC does not flicker; an unplugged laptop goes to Balanced and comes back by itself. Inside Opsis the tier Opsis reports is used while the setting is Automatic. Test variable `OPSISNEWSCRAWLER_FORCE_TIER`. Details in `docs/PERFORMANCE.md`. 30 tests with simulated specs (the free runner is a Low PC).
- **Installer end-to-end test on clean Windows (free GitHub runners)**: workflow `installer-e2e` builds the setup once and, on clean `windows-2022` / `windows-2025` machines, installs the previous published version (also the per-user 0.17.0 with its program running and its start-up entry), upgrades to the new machine-wide setup and checks the registry, the folders, the start-up entry, the shortcuts and that the settings survive; starts the program, runs the settings and layout audits with the detected, a forced Low and a forced High tier; uninstalls and checks that nothing is left. Report and logs as artifacts. `tools/e2e-installer.ps1` refuses to run outside a disposable machine. Not checked by it: the UAC prompt, SmartScreen, a real graphics card, several monitors, per-monitor DPI.
- Not run yet: the workflow itself (it needs the first push).

## 0.18.8 — 2026-10-30
- **The bar built into the taskbar is no longer labelled "experimental"**: the mark was removed from the position choice in the settings (all 14 languages).

## 0.18.7 — 2026-10-30
- **Settings are saved by themselves.** There is no Apply button any more: a switch, a drop-down list, a number, a slider or a text takes effect about 0.6 seconds after the change (typing and dragging make one save), also inside Opsis; a pending change is saved when the page or the window is left. The Close button is gone too (the window has its X). The bottom line says "Every change is saved immediately." (the note announced in 0.18.5 had been missing).
- **Reset** of a card is saved at once as well.
- **Export / Import of the settings** moved to the new card "Backup of the settings" on the General page.
- Texts that mentioned "Apply" were changed in all 14 languages.

## 0.18.6 — 2026-10-30
- **Fix: an update from 0.17.0 left two copies and did not update.** The setup now removes the older per-user copy *first* and checks the result: it ends the running program of that exact folder only, runs its uninstaller, verifies that the uninstall entry and the folder are gone (retries), cleans its own leftovers, removes the per-user start-up value, and stops with a message if something remains. A running program no longer blocks the removal.
- **Update helper**: the setup is started with an explicit UAC request (`-Verb RunAs`), the program really ends (a fallback exit after 8 seconds), and the result (ok / failed with exit code, also "UAC refused") is written to `%LocalAppData%\OpsisNewsCrawler\update\last-update.log`; a failed update is shown once at the next start (never silent).
- **Two copies at start**: when an older per-user copy is still installed next to the machine-wide one, the program asks (once a week) to remove it, with the same safe steps as the setup; a wrong start-up entry (a build folder, the old folder) is repaired.
- **Start with Windows**: one per-user value written by the program itself; the setup no longer writes a machine-wide start-up value (0.18.0 / 0.18.5 did, which could duplicate the entry) and removes that old value; an earlier start-up choice is carried over.
- **Fix: tests and probes touched the real registry.** The settings audit called the real "Apply" and rewrote the user's start-up value with the path of the build under test. Every probe run (own `--config`, `--snapshot*`, `--audit*`, `--test*`, `--make*`) now uses an isolated registry tree; unit tests use an in-memory registry.
- **Fix: a clean installation ignored the setup's choices** (language, default bar) because `first-run.json` was applied only when a settings file already existed; and every silent update rewrote `first-run.json`: it is now written only for a fresh installation.
- 24 new tests (migration, start-up entry, update log, helper script, probe isolation); translations in 14 languages. Documented for the other products in `UPDATE-MIGRATION.md`.
- **Not verified**: the setup itself was not run (compile only); the removal of a real per-user copy and the UAC path need a disposable Windows machine.

## 0.18.5 — 2026-10-29
- **Settings in the Windows 11 style**: the yes/no settings are now switches (`FlatToggle` of Opsis.UI 0.2) with the label on the left and the switch on the right, and the main ones have a one-sentence description under the label; every card of the settings has a **Reset** link that puts only that card's controls back to their defaults (nothing is saved until Apply); a note says that every change takes effect with Apply and that no setting needs a restart. Mirrors for right-to-left languages.
- **One crawler at a time**: the stand-alone program and the Opsis plugin share one mutex, so they never run two bars (and two writers of the settings file); the program says "already running" when the plugin owns it.
- **Quality gate**: `tools/ci-audit.ps1` runs the settings audit and the layout audit in English, Greek, German and Arabic; GitHub Actions runs it on every push after the build and the tests. The audits now return an exit code (0 = clean); helper controls of forms are recognised as UI-only.
- **Verified live**: the detail card with its real OpenStreetMap map (picture saved by `--snapshot-hazard-card`); the card shows the depth once ("12 km").
- **Shared themes**: the named themes (Midnight, Forest, Dawn, Contrast) come from the shared theme file `OpsisThemes` of Opsis.UI 0.2.1, the same in Opsis, the Crawler and Appearance.
- **Documentation**: `docs/COEXISTENCE.md` (program and plugin together) and, outside the repository, `UPDATE-MECHANISM.md` (exact rules, buttons and messages of the update mechanism, and how it differs from the target of the family).
- Translations of every new text in all 14 languages.
- **Left for later (0.18.6)**: running the setup on a disposable Windows machine (UAC, removal of an old per-user install, switching between the separate and the integrated install), "Later / Skip this version / What's new" in the update notification, descriptions under the remaining switches.

## 0.18.0 — 2026-10-29
- **A picture for every kind of disaster**: earthquake (seismograph), wildfire (flame), flood (waves and a drop), storm (cloud and lightning), volcano, drought (sun over cracked ground), tsunami (breaking wave) and other (exclamation mark), drawn in code in the colour of the alert level (yellow, orange, red).
- **World by continent**: the region "World" of the disaster flow now shows one block per continent; each block starts with the picture of the continent and its name (Europe, Asia, Africa, North America, South America, Oceania, Antarctica), then its events.
- **Detail card**: a click on an event opens a card with a live map, kind, place, magnitude (with the spread between the organisations), depth, time, alert level, the organisations that report it with a link to each, and the official page. Links open in the default browser; only the event's own https addresses are accepted.
- **A broken item no longer hides the rest**: USGS, EMSC, GDACS and EONET are read item by item; an item without a time or a coordinate (for example a GDACS entry without `<long>`) is counted and left out, the others stay. The bar and the settings tell "nothing is happening" from "some items could not be read: the list may be incomplete". 8 new tests with broken data.
- **Installed in Program Files**: the setup is machine-wide (administrator rights, `{autopf}\Opsis News Crawler`, 64-bit). An earlier per-user installation (`%LocalAppData%\Programs`) is found and removed first (uninstall entry, start-up value); the settings in `%AppData%\OpsisNewsCrawler` stay. An integrated install goes into `<Opsis folder>\plugins` when Opsis is in Program Files (protected folder), otherwise into `%AppData%\Opsis\plugins`, where Opsis asks the user once to approve the exact files (plugin trust model of Opsis 2.2.0). The family catalogue looks in Program Files first.
- **Robustness**: every `async void` handler now catches everything (a failing feed test, "add from site", history backfill or family download could have ended the program); all HttpClients have a timeout and a size limit (checked); no blocking waits on the UI thread (checked).
- Translations of every new text in all 14 languages; Opsis.UI 0.1.0 controls unchanged.
- **Left for 0.18.1**: the settings pages in the Windows 11 style (label + one-sentence description on the left, control on the right, a "Reset" per card, "applies now / needs restart" marks).

## 0.17.0 — 2026-10-29
- **Shared controls**: the buttons, check boxes, sliders, drop-down lists and the drop-down menu look now come from the new shared library **Opsis.UI** (`libs\Opsis.UI.dll`, source in the Opsis.UI repository) that Opsis and the other Opsis apps will use too; the Crawler's own copies are gone. Colours come from theme tokens (`IOpsisTheme`), which the Crawler's `Theme` supplies live.
- Better controls everywhere: check boxes support the "mixed" state, a focus ring for the keyboard, scale their box, tick and corners with the monitor DPI and mirror for right-to-left languages; sliders take the focus on click, answer Home / End / PageUp / PageDown, the wheel (while focused), and raise the change event only when the value really changes; drop-down lists open with F4 / Alt+Down / Space and mirror for Arabic.
- 33 tests of the library (painting on the parent colour, DPI sizes, RTL, keys, events) and pictures of every control at 100 / 150 / 200 % in both themes. Crawler tests: 353.

## 0.16.2 — 2026-10-29
- **Security audit** (report in `docs/SECURITY.md`, trust model and open items included). Fixed: downloads of updates and of family setups now stop unless the *final* address after redirects is GitHub or its CDN; the checksum file is read with a 4 KB limit; the update setup is saved as `.part` and renamed only after the SHA-256 matches; the WebView2 bootstrapper must be signed by exactly "Microsoft Corporation" (path passed in an environment variable, temp folder removed afterwards); asset names must be plain file names; "Open" in the family window starts only an existing .exe; the GDACS feed is parsed without DTDs (entity-expansion attack) and geocoding / feed discovery answers have size caps; `crawler.log` no longer contains the Windows account name. No vulnerable NuGet packages.
- Open: no code-signing certificate, plugin DLL integrity is the host's job (Opsis), the update trust root is GitHub itself.
- Translations of the history entry in all 14 languages. Tests: 353.

## 0.16.1 — 2026-10-29
- **Disasters flow**: natural disasters have their own page in the Sources group of the settings (it was a card of the weather page in 0.16.0).
- **Speed per bar**: the main bar, its second half (split bar), the second bar, the desktop bar and the bars of the other monitors each have their own speed (0 = like the main bar). The mouse wheel changes only the bar, or the half of a split bar, it is turned over. New card "Speed of each bar" on the General page.
- **Yahoo catalogue**: the Markets page lists the whole built-in catalogue to pick from (more than 100 instruments in 7 groups: indices, commodities, currencies, crypto, Athens shares, US shares, ETFs; every symbol checked against the chart service on 2026-10-29), with a group filter and instant filtering by typing; Search still asks Yahoo for anything else.
- **Universal sizes**: all settings cards keep the same width and the content adapts inside them; labels of setting rows wrap instead of being cut off in long translations; all cards of the Opsis family window have the same height. A layout audit (`--audit-layout <report>`) checks every page in every language: it found the Euronext shares card (up to 846 px in German) and the weather card overflowing; both fixed; the audit reports nothing for all 14 languages.
- Translations of every new text in all 14 languages. Tests: 326.

## 0.16.0 — 2026-10-27
- **Natural disasters** (new bar content "Natural disasters"): earthquakes from USGS and EMSC, and events from GDACS (UN/EU) and NASA EONET (fires, floods, storms, volcanoes). The same earthquake reported by several organisations is one item with the average magnitude and the range (for example M5.7, range 5.6-5.8, 3 sources). Filters: region (Greece and neighbours, Europe, world), smallest magnitude, maximum age, kinds, sources, refresh interval (5-240 min, default 15). Each feed is fetched on its own, so one that fails only adds a notice. Tests: parsers, merging, filter, text.
- **Any place** in the weather list: search by name (Open-Meteo geocoding, any country), by Greek postcode (OpenStreetMap Nominatim) or by coordinates (37.78, 20.89 / 37.78N 20.89E). Added places are marked with a star and stay in the list (at most 60). Nominatim is used only when Search is pressed, at most once a second, with an identifying User-Agent. Postcodes name an area, not one place; the name or coordinates identify a place better. The Canadian/US postcode formats are not handled.
- **Animated icon** shows the current weather of the first weather city and the highest active alert (triangle colour: yellow, orange, red). The tray tooltip gives the same in words. The settings header icon always moves (the tray option only controls the tray icon).
- **Mouse wheel** over the bar changes its speed; the welcome guide now says so (14 languages).
- **Help**: the Help and Instructions pages have buttons for the welcome guide and the Opsis family window.
- **Raw materials**: Brent, WTI and natural gas use the Yahoo Finance futures (about 15 minutes delayed, one request per instrument at most every 15 minutes) instead of the days-old FRED/EIA values, but only when the Yahoo option is switched on (it is unofficial and off by default; Pyth Hermes needs a key since 2026-10). Without it the daily values stay, with their date.
- Translations: every new text (disasters, places, weather icon, guide line) is in all 14 languages; the test that fails on English left in other languages passes.
- Not done in this version (stated, not hidden): speed set per bar and per half of a split bar; a full search over the whole Yahoo catalogue in the settings; live verification of the disaster feeds on the owner's PC (only parsers and the feeds' current answers were checked).
- Tests: 308.

## 0.15.0 — 2026-10-27
- **The crawler themes are independent of Opsis**: inside Opsis you can now choose any crawler theme (Follow Windows, Light, Dark, Midnight, Forest, Dawn, Contrast, with or without the Windows accent). A new choice "Follow Opsis" uses the Opsis colours; existing installs are switched to it once, so nothing changes until you pick another theme.
- **Welcome guide**: six short pages with the animated icon, shown on the first start of a new major/minor version (not inside Opsis, which has its own), from the tray menu "Welcome guide", with "Don't show again". Closing it (Finish, Skip, Esc) shrinks and fades it into the header icon of the settings window when that is open, otherwise into the tray area (a plain fade when animations are off or the PC is Low-tier).
- **The Opsis family** window (tray menu): one card per app of the shared catalogue (installed state read from the registry/known paths, "Update available" from GitHub, Open, Install / Download, Details). A download needs your confirmation (file, size, source), comes only from the app's own GitHub releases, is checked against the SHA-256 (GitHub digest or the .sha256 file) and deleted on a mismatch, and is never started by the program. Catalogue: `suite/apps.json` of the Opsis repo, fetched at most once a day (5 s timeout, https and GitHub hosts only, 256 KB), with a copy built into the program.
- **Update notice**: first check 30 s after the start, then every 24 h, ETag so an unchanged answer is free, once per version, not while a full-screen app is in front, and not inside Opsis (Opsis announces).
- Inside Opsis the plugin only adds the two menu entries; nothing is shown by itself.
- Fixed: in 0.14.7 twelve language files contained an unescaped quotation mark in the history text and could not be read (menus showed raw keys); a new test checks that every language file is valid and has the same keys and placeholders.
- 14 languages for all new texts.
- **Animated icon** (settings header, welcome guide, family window, tray, title bar) now passes six symbols: newspaper, ball, shield, economy, **weather** and **natural-disaster alert**; the program icon (`app.ico`) shows the same six.
- **Bug audit** (`--audit-settings <report>` changes every check box, drop-down, number box and slider of the settings and reads the result back): 59 controls checked, 51 reach a setting and are shown again after reloading, 4 are input fields of "add" forms (nothing to save), 4 were not reachable. Found and fixed by reading the controls: **no keyboard operation** - the flat buttons could not be reached with Tab, the drop-down list ignored Up/Down/Home/End/F4/Space/Enter, the slider ignored the arrow/Page/Home/End keys, and none of the four showed where the keyboard focus was. Now all four are keyboard-operable with a visible focus ring (checked by the audit's keyboard section: 11 of 11). **Still open / not verified**: layout at 150 % and 200 % system scaling (the bar itself is checked at those heights, the settings window is not), Arabic layout of every settings page, and the settings page hosted inside Opsis.
- Installer: wizard pictures made from the app artwork at 100/125/150/200 % (`--make-brand-art`); the release script also builds a portable zip, both with `.sha256`, and collects everything in `release\<version>-assets`.
- Repo: README rewritten (icon, current features, new screenshots in dark and light, SHA-256 verification steps, requirements, third-party notices, the Opsis family), social-preview image (`docs/img/social-preview.png`); removed the abandoned `docs/archive`, the old per-release notes of 0.11-0.14, the zip hand-off note and the outdated screenshots; the CI version check no longer hard-codes 0.11.5.3 (it was failing on every push) and now checks that all versions, the installer, the About text and the changelog agree.
- Translations: the history entries 0.14.3 to 0.15.0 and the "Windows accent colour" option, which had been left in English in twelve languages, are now translated in all 14; a new test fails when any text of the 14 language files is still English (except the product name, the MIT licence text and technical names). The translations were written by the model, not by native speakers, and deserve a native read-through (all twelve non-Greek/English languages).
- Tests: 245.

## 0.14.7 — 2026-10-23
- The desktop bar follows the option Keep it above other windows in every case (0.14.5 forced it on top while standing in for a hidden taskbar).

## 0.14.6 — 2026-10-23
- Auto-hide taskbar: detected correctly on Windows 11 (the taskbar is slid down to 1-2 pixel rows, not cloaked), so the bar inside it hides and the desktop bar takes over. Verified live with the Windows auto-hide on.

## 0.14.5 — 2026-10-23
- Standalone theme choices match Opsis: Midnight, Forest, Dawn, Contrast and an option for the Windows accent colour. Inside Opsis the theme controls are hidden (Opsis pushes its theme).
- Smoother animated icon (header 25 fps, tray 60 ms, 64-96 frames per loop).
- The desktop bar can stand in for a hidden auto-hide taskbar; `--test-taskbar-hidden` simulates it; runs with their own `--config` no longer collide with the running instance. Tests: 128.

## 0.14.4 — 2026-10-23
- The same story from different publishers (different wording) is shown once (word-set overlap, accents ignored).
- Feeds use ETag / If-Modified-Since; per-feed health (last success, failures in a row) is tracked in the provider.
- After resume from sleep, news, quotes and weather refresh after 6 s.
- Review corrected: exact-title de-duplication already existed. Tests: 119.

## 0.14.3 — 2026-10-23
- The icon is rectangular: the breaking-news intro draws the whole artwork (four news symbols) over the full bar height, crisp at 100/150/200 % DPI (rendered at the final pixel size, only scaled down while it grows); the intro echo ring is a rounded rectangle.
- Settings header icon is the same wide icon. Letter badges and favicon plates are rounded squares, not circles; favicons are kept at 64 px and scaled down; the icon next to a headline grows with the bar (20 px at 42 px).
- New --snapshot-bar <png> switch; review with proposals in CHANGELOG.md (historical review section). Tests: 113.

## 0.14.2 — 2026-10-22
- Severe-weather alert: clicking it opens the warnings page (meteo.gr) and the bar returns to normal news. Before, nothing opened and the bar stayed red and static for 30 minutes.
- While only alerts without an article (weather, price limits) are active, the normal news keeps scrolling after them so the bar never looks frozen. Clicking a price-limit alert dismisses it.

## 0.14.1 — 2026-10-22
- Breaking news: clicking an urgent headline opens it and the bar goes straight back to normal news (before, it stayed red and showed only the other urgent items until the time ran out).
- New breaking-news sound: a newsroom-style stinger (whoosh, three bell hits and a ringing chord, ~2.3 s) instead of a plain beep.
- Default bar position: inside the free part of the taskbar, between the weather and the date.
- The desktop bar has the same glass/transparency as the Opsis DeskStrip, and rounded corners are drawn by Windows (no jagged edges).

## 0.14.0 — 2026-10-22
- **Low-power mode inside Opsis**: when the host reports the Low hardware tier, the bar scrolls at ~30 fps instead of ~66 and polls the taskbar every ~90 ms instead of 30 ms. The scroll is time based, so the visible speed does not change.
- The plugin contract gained the optional `IPluginProfileAware` (the source in this repo was missing it although the Opsis host already shipped it).

## 0.13.8 — 2026-10-21
- **MACD**: a panel under the chart (lines and histogram) and a third back-test strategy (MACD crossover).
- **News mood** page in the market analysis: simple Greek/English word lists on the loaded headlines (negation aware), overall mood, per watched share and a list of the strongest headlines. A rough guide, not investment advice. 14 languages.
- **The animated program icon** is shown in the header of the settings (own window and the page inside Opsis) and the title-bar icon of the settings window moves too, under the same condition as the tray icon.
- **Updates follow the logic of GearWin's self-update**: a card with the current version, "Check now", "Download & install", "What's new" and a progress bar; a check at every start and every 12 hours (on by default, also for existing settings once; waits for the network), a tray notification once per version, a confirmation before anything is installed, only this repository's GitHub releases (https, exact path, exact file name), the SHA-256 that GitHub publishes for the setup (fallback: the .sha256 file; without either nothing runs automatically and the release page opens), a mismatch deletes the file, the hash is checked again right before the setup starts, the setup runs silently after the program has ended and the program opens again.
- 8 new unit tests (85).

## 0.13.5 — 2026-10-21
- **Bar styles are now visible on the full-width bars**: a rounded or pill main bar (and the second and monitor bars) floats with a 28 px margin and a thin outline instead of reaching both screen edges, where the curves were invisible.
- **Yahoo Finance catalogue** (opt-in with the same switch as the price history, off by default, unofficial): search any share, index, currency, commodity, ETF or crypto that Yahoo offers (one request per search, only when you press Search) or add ready-made groups (indices incl. the Athens General Index, commodities, currencies, crypto); they show on the bars like the other prices. Safety limits: at most 30 instruments, at most one request per instrument every 15 minutes (a cached answer in between), requests one after the other with a pause, a 6-hour stop at the first 401/403/429, nothing is bypassed.
- The Yahoo settings text no longer mentions other services.
- StoreKey is no longer written to the settings file.

## 0.13.2 — 2026-10-21
- Bar styles (rectangle, rounded, pill) now really apply: the window shape was not set when the window was created later; the main, second and monitor bars have a style too (Bars → Placement). Desktop bar style as before.
- Settings → Bars: the monitors card sits right under the main bar.
- Energy prices work again: FRED now serves a bot-check page, so the EIA public history pages are the fallback.
- Everything that was only in Greek/English is now translated into all 14 languages: ~100 UI texts (settings sections, weather conditions, article menu, alerts, feed-test messages), Help, Instructions and the newest version history (older history entries and the MIT licence text stay English).
- The "Monitors" settings are now the last section of the Bars page, after the desktop bar.
- QA pass over the settings: every control of the panel was driven in-process in all 14 languages (no raw keys, no exceptions), buttons clicked, Apply saved and reloaded.

## 0.13.1 — 2026-10-21
- All new texts of 0.12.8–0.13.0 translated into the 12 other languages (analysis window, back-test, fear & greed, assistant, bar styles, tray, weather details, network messages). Help/Instructions/History/License remain English in those 12 languages.
- Optional price history from Yahoo Finance (off by default, unofficial, at the user's own risk): charts, back-test and gauge work from the first day. Stooq is not supported (bot check).
- Bollinger bands on the candlestick chart; Euronext shares of other markets and the portfolio now find their stored prices (store key MIC:ISIN).

## 0.13.0 — 2026-10-21
- **Market analysis window**: candlestick chart (SMA20/50, hover figures; exact open/high/low/close for Athens shares from the trade file), back-test (SMA crossover, RSI), fear & greed gauge computed from the stored prices, and an optional assistant using the user's own Anthropic key (encrypted for the Windows account, not exported, nothing sent until Send).
- **Settings window**: one left navigation rail instead of two rows of buttons; the Bars page now holds every bar setting in clear sections (placement, what each bar shows, desktop bar).
- Desktop bar styles (rectangle, rounded, pill); the bar preview is now a miniature screen plus readable close-ups of every bar.
- Tray icon: one Pause/Resume item; the Opsis tray menu gets Close and Open for the crawler.
- Prices are stored as daily candles (`quotes-cache-ohlc.json`); 8 new unit tests (64 in all).

## 0.12.8 — 2026-10-20
- While an auto-hiding taskbar (and the bar inside it) is hidden, the desktop bar appears at the place and size the user chose (option in Bars, on by default, 14 languages). Tested with the Windows auto-hide switched on and off again.
- MotionDesk → Opsis rename finished in the plugin folder: the installer removes old `OpsisNewsCrawler.MotionDeskPlugin.*` files and the release script refuses any MotionDesk-named file in the payload.
- Opsis (1.9.8) adopted `installer\dependencies.iss` and added a plugin Uninstall action; no change needed here.

## 0.12.5 — 2026-10-20
- **Merged** the parallel 0.11.5.3 line (alert sound, severe-weather warnings, weather map, desktop bar, OPML, settings export/import,
  tray snooze, 3-tab settings) with 0.8–0.10. Build 0/0, 56 unit tests.
- New application icon + animated notification-area icon (news, sports, defence & diplomacy, economy passing right to left).
- New news categories: Defence & Diplomacy, Sports (feeds verified live).
- Portfolio window (stonks-cli idea): value, profit/loss in euro, today, RSI, SMA20/50 signal.
- Dependencies page in the installer (`installer\dependencies.iss`) and in Information; `/DEPS=` for silent installs.
- Position tab merged into Bars; all cards the same width.
- Weather/map window at the far right edge, touching the top of the bar or taskbar.
- Embedded bar slides with an auto-hiding taskbar.
- Plugin renamed `OpsisNewsCrawler.OpsisPlugin.dll`; plugin contract assembly version frozen at 0.8.0.0; `tools\release.ps1` checks both.
- Pyth Hermes needs an API key now (HTTP 401): paused for 12 h, daily EIA prices used.
- While an auto-hiding taskbar is hidden (and the bar inside it with it) the desktop bar appears at the place and size the user chose (option in Bars; on by default).

## 0.10.2 — 2026-10-15
- Update inside Opsis: download, SHA-256 check, silent install after Opsis closes. Log of the embedded bar's geometry.

## 0.10.1 / 0.10.0 — 2026-10-14
- Weather for 71 Greek cities (bars and a small desktop bar), scrolling settings tabs, equal effects for the weather bar.

## 0.9.x — 2026-10-14
- A bar per monitor, "Read later" (Ctrl+click), right-to-left layout, optional update check, select-all for shares, independent price sources
  with retry and log, bars on/off, crypto and currencies.

## 0.8.x — 2026-10-13/14
- 14 languages (app and installer), Euronext catalogue (all shares of an exchange), memory/security fixes, bar preview in settings.

<!-- R5-CONTINUITY {"id":"R5-GOV-CONTINUITY-V2-DEV","baseline":"4146740418400d2928a4e5a0e7e30a9ca6a2f9c0","requirements":["R45-GOV-01","R45-GOV-04"],"existing":"V1 reusable check 9ea53a9ea823db4dfe0fdef574ff30402bc99c8e; validated V2 c29935ac59491fa303cf9ad36843440a22bdcaed, central run 50835892359 (30 regression cases, both jobs PASS).","delta":"Change only the existing reusable workflow pin to V2; record this exact governance delta in the existing journal.","paths":[".github/workflows/r5-continuity.yml"],"preserve":["Existing application source and branch history","All prior approved requirements, assets and local journals","Native CI, editorial, design and release gates"],"design":"Nonvisual governance-only change; no application or artwork modifications.","tests":"Central V2 30/30 PASS; exact repository invocation pending.","limitations":"Structural validation only; no branch protection or application certification."} -->

<!-- R5-CONTINUITY {"id":"R5-NEWS-OWNER-20261222-01","baseline":"21902430200bcf3e86a8bc50b49617ff7d866893","requirements":["OpsisNewsCrawler-N03","OpsisNewsCrawler-N07","NEWS-02","R45-LNX-09"],"existing":"History shortcut hardcodes right main half although canonical SlotPickers support all bars; weather links hardcode obsolete warnings.cfm; meteo.gr/alerts.cfm public hazard map found.","delta":"Add whole/left/right destination for main, secondary, desktop and configured monitor bars; keep other half where possible; use News as counterpart when splitting a whole feed; reuse localized position labels; replace obsolete weather link; record Linux hold and proactive full-function audit.","paths":["src/OpsisNewsCrawler.Windows/SettingsPanel.History.cs","src/OpsisNewsCrawler.Windows/SettingsAudit.cs","src/OpsisNewsCrawler.Core/BarSlots.cs","tests/OpsisNewsCrawler.Core.Tests/BarSlotsTests.cs","src/OpsisNewsCrawler.Windows/TickerHost.Weather.cs","AGENTS.md","CHANGELOG.md"],"preserve":["Existing feed engine, config schema and Apply workflow","All prior requirements and shared UI/ABI pins; no release or new service"],"design":"Reuse existing history card, shared dropdown and button; no new renderer. Actual screenshot acceptance pending.","tests":"Nine assertions in placement regression; exact CI pending.","limitations":"Disabled bars still require enabling through normal settings; public hazard page is not an individual official bulletin. Widgets, plugin separation, provider freshness and full runtime audit remain open."} -->

<!-- R5-CONTINUITY {"id":"R5-NEWS-OWNER-20261222-02","baseline":"48785d6e9bb5deef21210d29c5e5d3e2e22f325a","requirements":["OpsisNewsCrawler-N02","OpsisNewsCrawler-N07","NEWS-03"],"existing":"FRED fallback only on error, in-memory cache can regress, optional Yahoo futures percent inferred from spot, gold-api missing timestamp defaulted to now. EIA public history URLs verified accessible but same underlying daily series.","delta":"Consult existing EIA on old successful FRED data, choose newest dated daily observation, guard cache against older observations, sort daily rows, remove cross-instrument percent inference, mark old energy dates and require actual gold/crypto timestamps, block stale commodity urgent alerts.","paths":["src/OpsisNewsCrawler.Core/Quotes.cs","src/OpsisNewsCrawler.Core/PriceAlerts.cs","src/OpsisNewsCrawler.Core/EiaDaily.cs","tests/OpsisNewsCrawler.Core.Tests/EiaTests.cs","tests/OpsisNewsCrawler.Core.Tests/P2PriceAlertsTests.cs","docs/DATA-SOURCES.md","CHANGELOG.md"],"preserve":["Existing free-provider constraint, hourly FRED cache, optional Yahoo opt-in and limits","Existing quote store, UI keys and ABI; no new API or release"],"design":"Existing ticker text gains warning and full date for old energy observations; no mock or separate renderer.","tests":"Six freshness/selection assertions and three parameterized stale alert cases authored; exact CI pending.","limitations":"Same official FRED/EIA upstream can still be days late; no verified independent real-time free keyless source. Existing Yahoo futures provenance beyond this scoped fix needs review; actual UI/live provider acceptance pending."} -->

<!-- R5-CONTINUITY {"id":"R5-NEWS-HISTORY-UI-ACCEPTANCE-20261222","baseline":"e71f99b1042e0f88a56211157bb8da29893b45cd","requirements":["OpsisNewsCrawler-N03","NEWS-02"],"existing":"Prior placement source pass reused existing position captions, but HistoryPageTests still invoked the removed private main-bar-only method; discoverability/wording needed explicit localization.","delta":"Use specific placement captions in all 14 locale files and real UI button/selector regression covering main right, left, whole, secondary left and desktop whole; no test-only path, config schema or renderer changes.","paths":["src/OpsisNewsCrawler.Windows/SettingsPanel.History.cs","tests/OpsisNewsCrawler.Plugin.Tests/HistoryPageTests.cs","CHANGELOG.md","src/OpsisNewsCrawler.Core/Locales/en.json","src/OpsisNewsCrawler.Core/Locales/el.json","src/OpsisNewsCrawler.Core/Locales/de.json","src/OpsisNewsCrawler.Core/Locales/fr.json","src/OpsisNewsCrawler.Core/Locales/it.json","src/OpsisNewsCrawler.Core/Locales/es.json","src/OpsisNewsCrawler.Core/Locales/pt.json","src/OpsisNewsCrawler.Core/Locales/tr.json","src/OpsisNewsCrawler.Core/Locales/ru.json","src/OpsisNewsCrawler.Core/Locales/zh.json","src/OpsisNewsCrawler.Core/Locales/ja.json","src/OpsisNewsCrawler.Core/Locales/ko.json","src/OpsisNewsCrawler.Core/Locales/ar.json","src/OpsisNewsCrawler.Core/Locales/hi.json"],"preserve":["Existing feed source, no duplicate provider; prior tests preserved and obsolete direct method invocation replaced","Canonical shared controls, automatic settings saving and monitor-specific bar policy"],"design":"Explicit localized placement/action captions in existing settings card; real screenshots pending.","tests":"14 JSON documents parsed and keys verified; actual STA test expanded; CI pending.","limitations":"Physical multi-monitor and full localization layout not yet certified; disabled bars remain explicitly disabled."} -->

<!-- R5-CONTINUITY {"id":"R5-NEWS-OWNER-20261222-05","baseline":"1d02b32bba37ebcfe34807fa06c39eee6b704112","requirements":["OpsisNewsCrawler-N03","OpsisNewsCrawler-N07","NEWS-02"],"existing":"Weather alerts demand required bars even with visible breaking widget; RSS refresh discarded linked weather notices and extended breaking deadline every poll; shared map link polluted read history; closing bars retained breaking state.","delta":"Use existing demand lease for forecast warnings in visible breaking widget; keep active dated forecast snapshot with one-hour expiry using existing minute tick; announce only on enabled bars and preserve checkpoint; separate forecast identities from article links; do not extend breaking deadline for already announced RSS; clear red state when bars stop.","paths":["src/OpsisNewsCrawler.Windows/TickerHost.cs","src/OpsisNewsCrawler.Windows/TickerHost.Weather.cs","src/OpsisNewsCrawler.Windows/TickerWindow.cs","tests/OpsisNewsCrawler.Plugin.Tests/RuntimeDemandTests.cs","CHANGELOG.md"],"preserve":["Existing scheduler, forecast source, news reader, config schema and ABI","Widget-only path never starts bar or consumes announcement checkpoint; Linux hold"],"design":"Reuse existing breaking widget and ticker, no parallel UI or timer. Native screenshot pending.","tests":"Prior exact candidate Windows, installer and continuity runs 51129876967/51129876569/51129878246 passed; extend existing STA RuntimeDemandTests with injected forecast results, visible-widget demand, clear, no bar or checkpoint; exact candidate tests pending.","limitations":"The test may start a normal asynchronous forecast request, which is cancelled when demand ends; injected result is deterministic. No physical or live-source certification. Plugin separation and overlap enrichment still require acceptance."} -->

<!-- R5-CONTINUITY {"id":"R5-NEWS-OWNER-20261222-06","baseline":"b282e3a6a744b8fdd4bdcd91a4ea1ffc195b9f84","requirements":["OpsisNewsCrawler-N01","OpsisNewsCrawler-N06","NEWS-02"],"existing":"Hosted tray close called full runtime Stop, removing cached settings and widgets; import copied BarsEnabled before SetBarsEnabled and short-circuited actual window transition; hidden ticker could reopen with obsolete contents; status message created a fresh timer each change.","delta":"Tray hide/show only bars using existing runtime and persistent master switch; preserve explicit host Stop ownership release and safe mode; import through physical bar transition with pending autoapply cleared; refresh content on start; reuse a single disposed status reset timer.","paths":["src/OpsisNewsCrawler.Windows/SettingsPanel.cs","src/OpsisNewsCrawler.Windows/TickerHost.cs","src/OpsisNewsCrawler.OpsisPlugin/OpsisNewsCrawlerPlugin.cs","tests/OpsisNewsCrawler.Plugin.Tests/RuntimeDemandTests.cs","tests/OpsisNewsCrawler.Plugin.Tests/TrayMenuTests.cs","CHANGELOG.md"],"preserve":["Existing plugin contract, instance guard, tray keys, settings schema, shared UI and native host ownership","Linux hold; no release or default promotion"],"design":"Explicit Greek/English hide/show bar captions; reuse existing controls. No visual acceptance claimed.","tests":"Add STA import visibility regression and tray captions assertions; exact CI pending.","limitations":"No new widget placement engine. Explicit host stop/unload still stops all services. Need actual installed Spectrum compatibility and full physical acceptance."} -->

<!-- R5-CONTINUITY {"id":"R5-NEWS-OWNER-20261222-07","baseline":"2b5290c0c6f0cc6fd4e7499bf5bd150fae9d1cef","requirements":["OpsisNewsCrawler-N02","OpsisNewsCrawler-N07","NEWS-01"],"existing":"RSS age filtering after dedup can remove a recent item when an older identical item won; well-formed HTML HTTP 200 can replace cached RSS; parser ignored injected clock; live forecast parser accepted old dated payload.","delta":"Filter age before dedup and prioritize dated over undated; reject non-feed document roots before cache commit; use clock in parsing and source test; validate actual forecast horizon in live service.","paths":["src/OpsisNewsCrawler.Core/RssNewsProvider.cs","tests/OpsisNewsCrawler.Core.Tests/FeedEngine029Tests.cs","tests/OpsisNewsCrawler.Core.Tests/RssNewsProviderTests.cs","src/OpsisNewsCrawler.Core/WeatherAlerts.cs","tests/OpsisNewsCrawler.Core.Tests/WeatherAlertsTests.cs","CHANGELOG.md"],"preserve":["Existing RSS round-robin for dated reports, backoff and cache, no additional requests","Existing forecast rules and source, Linux hold"],"design":"Data correctness only; existing UI shows diagnostics through same status mechanism.","tests":"Add scripted HTTP and fixed-clock tests; prior audit 05 Windows PASS, installer cancelled when next candidate pushed; exact CI pending.","limitations":"No live provider sweep or network certification in this patch. Valid empty RSS remains accepted; relative Atom links still require review."} -->

<!-- R5-CONTINUITY {"id":"R5-NEWS-OWNER-20261222-08","baseline":"fb4a5b3ef62c27e3ad92fd7c10654a61f15059c2","requirements":["OpsisNewsCrawler-N06","NEWS-02"],"existing":"Widget Studio only edits configuration; users cannot see whether the five widgets render without navigating to a separate host catalog. Empty widget state is accessible text only.","delta":"Add opt-in live preview in the existing Widget Studio using exact CrawlerWidgetPanel; explicit desktop placement guidance, no second host or placement engine; release preview on navigation/hidden settings; display visible empty or disabled state.","paths":["src/OpsisNewsCrawler.Windows/SettingsPanel.Widgets.cs","src/OpsisNewsCrawler.Windows/CrawlerWidgetPanel.cs","src/OpsisNewsCrawler.Windows/SettingsPanel.cs","tests/OpsisNewsCrawler.Plugin.Tests/RuntimeDemandTests.cs","CHANGELOG.md"],"preserve":["Existing five widget identities, shared data owner, native desktop ownership in Spectrum, OPSIS.UI controls","Linux hold; no new window manager, scheduler or ABI"],"design":"Existing FlatCard and FlatComboBox with actual live control; Greek/English text consistent with existing widget studio; native visual evidence pending.","tests":"Add STA real control creation, demand and navigation disposal regression; no network fixture expected for disabled news feeds; CI pending.","limitations":"This is a live settings preview, not standalone persistent desktop placement. Spectrum's actual desktop admission and overlapping-widget enrichment still require host-side acceptance. New strings follow existing Greek/English widget studio fallback; full 14-language translation pending."} -->

<!-- R5-CONTINUITY {"id":"R5-NEWS-OWNER-20261222-09","baseline":"8c25fbf13566d110fb1185fd979f6516e197f2ec","requirements":["OpsisNewsCrawler-N01","OpsisNewsCrawler-N06","NEWS-02"],"existing":"Audit 07 Windows run 51151957153 and installer 51151957181 failed CS1929 in newly authored STA test: AppConfig.Normalize is internal to Core, inaccessible to Plugin.Tests. Audit 08 introduced a second such call.","delta":"Normalize both test fixtures through the real public Save and ReadForImport path instead of inaccessible Core method. No production API visibility change.","paths":["tests/OpsisNewsCrawler.Plugin.Tests/RuntimeDemandTests.cs","CHANGELOG.md"],"preserve":["Existing source changes, test isolation and public AppConfig API","Linux hold; no release or main promotion"],"design":"Test fixture correction only.","tests":"Actual prior failure confirmed from logs 157974596677 and 157974605675; cumulative candidate CI pending.","limitations":"This fixes the identified compile error, not proof of runtime PASS."} -->

<!-- R5-CONTINUITY {"id":"R5-NEWS-OWNER-20261222-10","baseline":"4e92dba4ffcc3f104e5f1904f69b622d364dbc0c","requirements":["OpsisNewsCrawler-N02","OpsisNewsCrawler-N07","NEWS-03"],"existing":"QuoteService matched all instruments by display symbol within provider; distinct Euronext markets/ISINs could receive wrong prices. Partial responses erased absent instruments and older responses could regress price cache.","delta":"Add optional exact source/MIC/code metadata to existing MarketQuote and populate built-in providers; match exact instrument; accept only unambiguous live legacy symbols; keep keyed newest cached observation per wanted instrument for partial failures with explicit UTC warning; exclude fallback from alerts and portfolio snapshot.","paths":["src/OpsisNewsCrawler.Core/Core.cs","src/OpsisNewsCrawler.Core/Quotes.cs","src/OpsisNewsCrawler.Core/Catalog.cs","src/OpsisNewsCrawler.Core/EiaDaily.cs","src/OpsisNewsCrawler.Core/YahooQuotes.cs","tests/OpsisNewsCrawler.Core.Tests/QuoteBackoffTests.cs","CHANGELOG.md"],"preserve":["Existing MarketQuote positional constructor, data cache format compatibility, settings and UI library","No new provider, no release, Linux hold"],"design":"Existing ticker and market widget quote text marks fallback with warning and observation time; no duplicate renderer.","tests":"Add two deterministic provider regressions covering same-symbol separate exchanges, partial fallback, regressing and recovering observations, and ambiguous legacy symbols. Prior exact audit09 Windows run 51152576943 PASS: 926 Core + 169 Plugin; new CI pending.","limitations":"Legacy cache without instrument identity is deliberately not reused for matching after upgrade until successful refresh. Provider-level cached/live provenance and spot/futures separation still require further audit. No live market-data certification or UI screenshot acceptance."} -->
