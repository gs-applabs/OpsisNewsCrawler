# Data sources — what was verified (2026-10-13)

All checks were done with a fetch tool from a sandbox (no raw-HTTP access to most sites), so "works" means
"the content is publicly returned", not "tested from the Windows app".

## News (RSS) — verified as valid RSS 2.0
| Site | URL | Notes |
|---|---|---|
| Ναυτεμπορική | https://www.naftemporiki.gr/feed/ | one item had an empty `<pubDate>` → parser tolerates missing dates |
| OT.gr | https://www.ot.gr/feed/ | |
| Bankingnews | https://www.bankingnews.gr/rss | pubDate not RFC822 (`2026-10-09 10:22:33 +0300`) → parser fixes `+0300` |
| Mononews | https://www.mononews.gr/feed | |
| ΕΡΤ | https://www.ertnews.gr/feed/ | |
| in.gr | https://www.in.gr/feed/ | |
| in.gr — world (Greek, international news) | https://www.in.gr/world/feed/ | verified; use as the Greek "International" default instead of BBC |
| iefimerida | https://www.iefimerida.gr/rss.xml | |
| BBC World (English) | https://feeds.bbci.co.uk/news/world/rss.xml | NOT verified (site blocked for the tool); keep as optional preset, not default |
| ECB / ATHEX announcements | athexgroup.gr publishes Atom 1.0 for company announcements | not yet used |

Not usable / not verified: capital.gr/rss (could not fetch), bankingnews `?format=feed` (returns HTML), ertnews category feed (error).
The owner wants Greek-language international news and **user-chosen sites**, see requirements.

## Market prices
| Source | Result | Decision |
|---|---|---|
| **Euronext Athens delayed trade files** `https://athens.euronext.com/en/market-data/data-services/delayed-feed` | Official, free, 15-min delayed. Listing page links `.../trade-document/PO_DAILY/Daily_PostTrade_YYYYMMDD_HH.MM.SS.csv` (newest first, 5 shown, a new cumulative-for-the-day file about every 15 min). `;`-separated, header includes `trading_date_time;isin_code;price;price_currency;...;quantity;...` (venue MIC column: `XATH` = cash equities with `GRS…` ISINs, `XADE` = derivatives with `GRV…`). **No ticker/name column — ISIN only.** Files stay available until midnight of the next business day. Page gives no explicit re-use licence; ATHEX info-services says delayed (≥15 min) data is free of exchange fees and needs no agreement. | **USE for Athens** (`AthensDelayedFileProvider`). Last price per ISIN = row with latest `trading_date_time`. Previous close: previous day's last file if listed, else local cache of yesterday's last price, else show no change. |
| Google Finance `https://www.google.com/finance/quote/{TICKER}:{EXCH}?hl=en` | Returned price + % + abs change + timestamp text for ASML:AMS, ADYEN:AMS, BNP:EPA, UCB:EBR, EDP:ELI, ENI:BIT. **Athens tickers (ETE, ALPHA, OPAP, HTO, EEE : ATH) returned "Page Not Found".** Oslo (OSL) and Dublin (ISE) could not be tested (rate limited). robots.txt has no Disallow for /finance, but Google's ToS forbids automated queries and EU users get a consent wall. | **Optional, opt-in, off by default, "unofficial / at your own risk"** for non-Athens Euronext exchanges (`GoogleFinanceQuoteProvider`). Raw HTML was never seen: parser must be tolerant (data-last-price attribute, else tag-stripped text pattern `price arrow_upward +0.94%`). Do NOT add consent-bypass cookies; if a consent page is detected, report it in the UI. |
| Yahoo Finance chart API `query1.finance.yahoo.com/v8/finance/chart/{symbol}?range=6mo&interval=1d` | Answers without a key (tested 2026-10-21: ETE.AT, GC=F; 129 daily candles). Yahoo's ToS do not allow automated use. | **Optional since 0.13.1, OFF by default, "unofficial, at your own risk"** (Sources > Markets flow > Price history, `AppConfig.HistoryFromYahoo`): only fills the stored daily history (`YahooHistory`), one request per instrument and day, 1 s apart, stops at 401/403/429, honest User-Agent, no cookies or crumbs, no limit bypass. Same status as the Google Finance option below. |
| Stooq CSV | robots.txt `Disallow: /` for everyone except two search bots, and since 2026-10 the CSV address answers with a JavaScript proof-of-work page ("verify your browser") = bot protection | **Not supported.** Passing the check would bypass bot detection. |
| live.euronext.com ajax (`getDetailedQuote`) | returns AES-encrypted JSON `{ct,iv,s}` | **Do not reverse-engineer** |
| athens.euronext.com `instruments/stocks` table | table is filled by JavaScript; endpoint unknown (needs browser DevTools network tab) | open question — if the XHR/JSON endpoint is found it would be the best Athens source (symbol, issuer, ISIN, last, %, time) |
| Python sample from the owner (Tkinter + Google Finance scraping) | URL in the sample is broken (`https://google.com{ticker}:ATH` — no `/finance/quote/`), relies on obfuscated CSS classes `YMlKec fxKbKc` / `Jw7C9b`, and Athens tickers are not found on Google Finance | not ported as-is |

## Athens ISINs (memory-recalled; all pass the ISIN check digit, **must be verified against live data**)
OTE GRS260333000 and Jumbo GRS282183003 were both seen in the real 2026-10-12 trade file (confirmed to exist).
Recalled, unverified: NBG GRS003003035, Alpha GRS015003007, Eurobank GRS323003012, Piraeus GRS014003032,
OPAP GRS419003009, PPC GRS434003000, Hellenic Energy GRS298343005, Motor Oil GRS426003000, Aegean GRS495003006,
Euronext Athens/ATHEX GRS395363005. The 2026-10-12 file also showed very active ISINs `GRS829003003`, `GRS830003000`,
`GRS831003009` (probably banks) that do NOT match the recalled bank ISINs — so ISINs may have changed or the recollection is stale.
=> The settings UI must let the user add `SYMBOL;ISIN;Name` lines, and the app should show "—" (never a wrong price) if an ISIN is absent from the file.

## Google Finance exchange codes seen working
AMS (Amsterdam), EPA (Paris), EBR (Brussels), ELI (Lisbon), BIT (Milan). Likely: ISE (Dublin), OSL (Oslo) — untested. Athens = ATH (not found).

## Added 2026-10-13 (verified from this Windows PC)
| Source | Use | Notes |
|---|---|---|
| Euronext Athens delayed trade file (`.../trade-document/PO_DAILY/Daily_PostTrade_YYYYMMDD_HH.MM.SS.csv`) | Athens quotes | Downloaded live: ~7 MB, 59 892 rows, cumulative for the day; listing shows only today's 5 files, so the previous close is cached locally. All 13 default ISINs were checked against the file and OpenFIGI (OPAP is now Allwyn AG `GRS419003009`; the banks are `GRS829003003` Eurobank, `GRS830003000` Alpha, `GRS831003009` Piraeus, `GRS533003000` Optima). |
| OpenFIGI mapping API (`api.openfigi.com/v3/mapping`) | development only: identify an ISIN | not used by the app |
| gold-api.com `GET /price/{XAU,XAG,XPT,XPD,HG}` | metals | "free to use 24/7, no rate limiting for real time prices" (site); no history without an API key, so changes come from the local cache |
| FRED public CSV `fred.stlouisfed.org/graph/fredgraph.csv?id=DCOILBRENTEU / DCOILWTICO / DHHNGSP` | oil and natural gas | U.S. EIA daily data, several days behind; shown as "daily price dd/MM" |
| `FeedDiscovery` | RSS auto-discovery | verified: `in.gr` → `https://in.gr/feed`; `bbc.com/news` → nothing found |

## athens.euronext.com ticker tape (checked 2026-10-14)
`/en/fragments/tickerTapeData?type=2` returns ~60 Athens shares (name, price, open, close, change) as JSON over plain HTTP; robots.txt does not disallow it. It is an internal site fragment (no published API/terms), so it is NOT used; the app keeps the official delayed trade file + OpenFIGI. Candidate fallback only.

## Weather (added 2026-10-14)
Open-Meteo (https://open-meteo.com, `api.open-meteo.com/v1/forecast`, `current=` variables): free for non-commercial use, no API key, data licensed CC BY 4.0 — the attribution is in the Weather tab note and here. One request carries up to 100 places (the 71 Greek cities take about half a second). Readings are cached 10 minutes, refreshed every 15. Terms: https://open-meteo.com/en/terms
Other keyless prices added the same day: gold-api.com (BTC, ETH), Frankfurter/ECB (currency pairs; robots.txt allows everything).


## Pyth Network Hermes (added 2026-10-15, not yet verified live)
`GET https://hermes.pyth.network/v2/updates/price/latest?parsed=true&encoding=hex&ignore_invalid_price_ids=true&ids[]=<id>...` — public, no key, one request for all ids. Used for Brent (Commodities.Index.BRENT/USD), WTI (WTI1M, 23/5), natural gas (NATGAS, 24/7). Prices are `price * 10^expo`; entries with a confidence interval above 2 % are dropped. If the answer is older than 30 minutes the bar shows its date; FRED/EIA (daily, about a week late) is the fallback. Terms of use of the service were not reviewed in depth: review before any commercial distribution.


## Update frequency of once-a-day sources (2026-10-17)
- ECB reference rates (Frankfurter): published once per working day (~16:00 CET); polling more often returns the same numbers. No verified free, ToS-clean live FX feed was found; Pyth FX feed ids were not verified, so they are not used.
- Euronext other markets: end-of-day files. EIA/FRED: daily, ~a week late (only a fallback now; Pyth is first).
- yfinance: a Python library that scrapes Yahoo Finance (Yahoo ToS forbids it); it cannot be a .NET dependency and is not used.

## Added 2026-10-20
- News feeds checked live (HTTP 200, valid RSS, items parsed by the real provider): Defence Point `defence-point.gr/news/feed/`, Defence Review `defencereview.gr/feed/`, Militaire.gr `militaire.gr/feed/`, Breaking Defense `breakingdefense.com/feed/`, Defense News (arc outbound feed), POLITICO Europe `politico.eu/feed/`, Gazzetta `gazzetta.gr/rss`, in.gr Sports `in.gr/sports/feed/`, BBC Sport, ESPN. Not usable: sport24.gr (403), Kathimerini diplomacy (410), pentapostagma.gr (404).
- Pyth Hermes `/v2/updates/price/latest` returns 401 (API key needed) as of 2026-10-20; the program stops asking for 12 h and uses FRED/EIA.
- Ideas (no code copied): stonks-cli (MIT) — portfolio/P&L dashboard; greek-stocks-ai (MIT badge, no licence file) — RSI and SMA crosses. Microsoft download links used by the dependency installer: `aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe`, `go.microsoft.com/fwlink/p/?LinkId=2124703` (WebView2 bootstrapper); run only with a valid Microsoft Authenticode signature.

## Added 2026-10-21 (after 0.13.1)
- FRED `fredgraph.csv` now answers with an HTML bot-check page (seen 2026-10-21): the energy prices (Brent, WTI, Henry Hub) were empty. Fallback: the U.S. EIA public history pages `eia.gov/dnav/pet/hist/RBRTED.htm`, `RWTCD.htm`, `eia.gov/dnav/ng/hist/rngwhhdD.htm` (US government data; robots.txt allows `/dnav`; one row per week, newest prices a few days old). Parsed by `EiaDaily`; live check: Brent 126.55, WTI 101.91, gas 3.22 (as of 2026-10-14). FRED is still tried first.

## Yahoo Finance catalogue (after 0.13.2)
- `YahooQuoteProvider` (`QuoteSource.Yahoo`, code = Yahoo symbol) uses the same chart address as the history (`v8/finance/chart/{symbol}?range=6mo&interval=1d`: one answer gives price, previous close, name, currency and 6 months of candles) and `YahooSearch` uses `v1/finance/search` (one request per button press). Tested 2026-10-21: GD.AT (Athens General Index), ^GSPC, ^GDAXI, EURUSD=X, BZ=F, AAPL; search "hellenic telecom" gives HTO.AT. All answer without key, cookie or crumb.
- Opt-in only (`AppConfig.HistoryFromYahoo`, off by default), unofficial, at the user's own risk (Yahoo's terms do not allow automated use). Limits in `YahooAccess`: 30 instruments, 15 minutes per instrument (cache), 0.9-1.6 s between requests, honest User-Agent, no cookies, 6-hour stop at 401/403/429. A VPN or any other way around a block is NOT part of the program.

## Natural disasters and places (added 0.16.0, tested live 2026-10-27/29)
| Source | Address | Notes |
|---|---|---|
| USGS | `earthquake.usgs.gov/earthquakes/feed/v1.0/summary/2.5_day.geojson` | Public GeoJSON, no key. One GET per refresh. |
| EMSC | `www.seismicportal.eu/fdsnws/event/1/query?format=json&limit=100&minmag=2.5&orderby=time` | FDSN web service, no key. |
| GDACS | `www.gdacs.org/xml/rss.xml` | UN/EU alert system RSS (earthquakes, cyclones, floods, volcanoes, fires, drought). The `geteventlist` JSON API answers 400 without an event type, so the RSS is used. |
| NASA EONET | `eonet.gsfc.nasa.gov/api/v3/events?status=open&days=10&limit=200` | Open events only; sea ice, snow, dust and similar non-emergencies are skipped. |
| Open-Meteo geocoding | `geocoding-api.open-meteo.com/v1/search` | Place names worldwide. **It does not resolve Greek postcodes** (a search for `54248` returned no result), so postcodes are not a primary key. |
| OpenStreetMap Nominatim | `nominatim.openstreetmap.org/search?postalcode=…&country=gr`, `/reverse` | Postcodes (centre of the postcode area) and recognising typed coordinates. Only on the user's Search; identifying User-Agent; at most one request a second; results are not bulk-stored. |
- Earthquakes of several organisations are merged when they are within 3 minutes and 60 km; the magnitude shown is the average (rounded to 0.1) and the range is kept.
- Raw materials: Pyth Hermes still answers 401 (key needed); Stooq is behind a bot check. With the Yahoo option on, Brent/WTI/Henry Hub use the Yahoo futures `BZ=F`, `CL=F`, `NG=F` (about 15 minutes delayed, unofficial, one request per instrument per 15 minutes). Without it the FRED/EIA daily values stay (a few days behind, labelled with their date).


## Economic calendar and indicators (post-0.30.1 candidate)
- BLS and Eurostat official ICS schedules: fixed endpoints; one explicitly requested fetch or optional hourly refresh while calendar view remains open. Actual live schedule acceptance passed.
- BLS public API v1: CPI-U all items NSA and civilian unemployment SA; Eurostat Statistics API: EU-27 HICP annual change and seasonally adjusted unemployment. Explicit fetch only, reference months, published figures, no forecasts inferred. Live acceptance at Pass 37 returned 66 BLS and 71 Eurostat observations.
- Free-source rule: no API keys, accounts, trials or subscriptions. The prior Alpha Vantage candidate was rejected by the owner and removed from active code. SmarterDividends (https://smarterdividends.com/dividend-api): keyless free JSON lookup by one ex-date for US-listed securities, attribution link required, 60/minute and 500/day/IP limits. Public endpoint returned 115 rows for 2026-12-01 during source inspection. Explicit user request only, one-minute cooldown and one-hour session reuse for same day; stop on refusal, declared entries only, no assumed currency. Live application acceptance passed at Pass 40: 222 declared ex-date/payment entries without credentials. Not a worldwide or commercial data license; no bulk extraction or paid fallback. Official Euronext Athens announcements page is a user-opened link, not an automated earnings calendar. SEC public filing APIs are keyless, but require fair-access client identification; not integrated. Automated earnings calendar remains open; JSON/ICS local imports remain available.
- Full JSON backup retains stored calendar fields; ICS is an interchange schedule and does not retain financial enrichment. The 1000-record storage cap remains; export refuses oversized JSON rather than silently truncating bytes.


## Free-source audit (Pass 41, 2026-12-01)
- Pyth Hermes price retrieval requires an API key since the 2026-08-26 upgrade (https://docs.pyth.network/pro/pyth-core-upgrade). Removed the active request path from FredEnergyProvider; existing free public FRED/EIA daily fallback remains, with historical offline parser retained for regression compatibility. The existing optional unofficial Yahoo functionality is not changed by this pass; review provider terms separately, no claim of approved redistribution.
- Euronext Athens publishes issuer announcements, corporate actions and financial-data RSS links at https://athens.euronext.com/en/rss. Added as optional presets only, with existing RssNewsProvider, source identity, retry policy and category selection; no default subscriptions, new service, calendar parsing or paid real-time feed. Pass 41 live Windows acceptance (46577614182) returned 20 records from each of the three feeds without credentials. Announcement publication dates are not automatically earnings dates.
- Optional legacy Anthropic assistant is a separate user-supplied-key feature, not a financial data provider. It remains unchanged; do not describe the whole application as credential-free until that separate optional feature is explicitly resolved. Open-Meteo's free non-commercial terms remain relevant for distribution.

- BLS/Eurostat schedule and observation views stop the affected endpoint after HTTP 401, 403 or 429 for the lifetime of that window. The other provider remains independently available; the optional schedule timer is removed if none of its selected sources remains available. No repeated background probes, no new credentials or storage. Existing data remains intact. Reopening the window is an explicit new session, not a bypass of a provider block.

- Calendar storage remains limited to 1,000 distinct valid events. On overflow, the next 90 calendar days (including today) take precedence, followed by the preceding 90 days, then the nearest remaining dates. Date-only records use the local reference day; timed records use the UTC day. Impact and stable ID resolve ties. The policy does not promise to retain every event when a window itself exceeds the cap. No storage expansion or extra requests.

- Automatic dividends: optional existing hourly calendar timer can now request one ex-date per tick, rotating today through the next six local calendar days. Off by default, only while the calendar is visible, first request after one hour, serial with selected BLS/Eurostat; no additional timer or burst. Same existing manual keyless endpoint, session cache and cooldown. A refusal stops the dividend provider for the current window; other sources continue independently. Actual future payment dates are retained only when declared by the endpoint. Official Athens financial calendar button opens https://athens.euronext.com/en/market-data/financial-calendar; no scraping or inference of future results. New exact tests pending.

- XOOMAR research-only live gate 46830848006: anonymous API returned HTTP 200 and 99 estimated US earnings dates; response included attribution and licence. Terms updated 2026-09-29 (https://xoomar.com/terms) permit personal/academic/internal tools and attributed excerpts, prohibit dataset redistribution and paid-product use without written agreement/appropriate licence. Do not treat successful HTTP as redistribution permission. No active provider added to exportable calendar; direct official Athens calendar and local ICS/JSON remain. No account or paid fallback.

- Production candidate: SmarterDividends request admission is shared across calendar windows in a process: one network attempt per minute, atomic reservation before I/O, explicit HTTP 401/403/429 refusal stops that provider until process exit. Cached reads do not reserve a network request. Existing timer, cache and local imports remain. The separate XOOMAR personal-preview research candidate is not included in this production candidate; public distribution permission remains unresolved.

## Development toward 0.31.0 — local historical quotes and network boundaries

The existing QuoteStore can move an unconfigured instrument whose last prices/backfill are more than 400 calendar days old into a recoverable per-instrument snapshot under `quotes-cache.json.archive/`. It preserves disabled watchlist items, portfolio positions, price alerts and transaction-linked instruments, processes at most 16 per UTC day only while quotes are demanded, verifies the cold copy before removing active entries and leaves cold copies available on reactivation. Include this folder in user backups; it is not disposable generated cache. Older applications do not read these cold files, so back up the data directory before downgrading. Original active limits remain 130 closes/400 candles; cold snapshots preserve older archived rows. Unreadable/oversized cold files are not overwritten.

Public RSS/asset transport pins the checked public DNS addresses for direct connections. A configured proxy that resolves arbitrary public targets remotely is intentionally refused rather than silently bypassed; explicitly configured local feeds retain their existing proxy behavior. Generated maps are limited to pinned Leaflet assets and OSM tiles, with no arbitrary frames. User-selected live pages permit public media/CDNs but reject literal private and unsupported resource schemes; Chromium DNS/proxy behavior is not a pinned-address guarantee. Physical enterprise proxy and WebView2 media/rendering acceptance remain required before claiming that environment supported.

- Pass 58 candidate: existing RSS/asset redirect guard supports anonymous HTTP proxies for public HTTPS only by locally resolving and filtering the target, issuing one CONNECT to a numeric public IP through the configured proxy, then letting .NET perform standard TLS to the original hostname. Refusal, authenticated/unsupported proxies, unresolved/private targets and public plain HTTP through a proxy still fail closed. No direct fallback, no hostname CONNECT, no provider retry. Live acceptance must establish whether the runner proxy permits numeric tunnels. Eurostat uses two sequential individually bounded 30-second requests, existing 1 MB body cap and caller cancellation; both series remain mandatory. No new timer or provider.

- Pass 59: all fixed economic data and schedule responses use the existing bounded streaming reader (1 MB per body), retaining status/refusal checks and cancellation deadlines. Proxy failures now give a non-sensitive route classification without logging any proxy address or credentials. Public HTTPS still requires verified numeric CONNECT through a supported anonymous HTTP proxy or the existing verified direct route; no fallback or weakened TLS validation. Added a local untrusted-certificate regression and per-adapter oversized-body tests.

## 2026-12-22 — energy observation age
EIA public history pages remain reachable (Brent/WTI/Henry Hub), but are the same official daily underlying benchmarks as FRED. An old successful FRED observation (3 calendar days or more) now triggers EIA comparison at the existing hourly cadence; older responses do not regress the in-process daily cache. A warning/date identifies old displayed energy prices. Gold/crypto require an actual reported timestamp, mark prices older than 30 minutes delayed and exclude them from urgent price alerts. Energy observations older than the 3-calendar-day policy cannot fire a new price alert. Do not compute futures percent changes from spot prices. No newer production-admissible keyless independent energy feed verified; Pyth key requirement and existing optional Yahoo restrictions are unchanged. No promise of live spot coverage.

## Energy observation basis (2026-12-22)
The configured FRED/EIA energy codes remain spot benchmarks. Optional Yahoo energy futures, when newer, are displayed as a separate explicitly identified contract with its own UTC timestamp, never a substitution for spot or input to spot portfolio valuations or price alerts. Yahoo remains disabled by default; failed requests reserve the same 15-minute interval. No independent live spot source has been verified. Spot observations at least three calendar days old remain dated display entries, not current valuations. Cached energy observations lacking verified basis are not reused as spot.


## 2026-12-23 — live acceptance and candidate endpoint discovery
Actual Windows run 51263384416: XAU/XAG/HG current within one minute, Athens/Patras Open-Meteo current, forecast and map resolver PASS. Brent spot dated 2026-12-15 (8.3 days old), so freshness FAIL. Individual Brent, WTI and Henry Hub acceptance must report separately. The official EIA petroleum prices table https://www.eia.gov/petroleum/prices/table.php?period=D&show_by=12_series&table_key=PET_PRI_SPT_S1_D and history page publish a JSON link https://www.eia.gov/petroleum/prices/data/12_series/D/history/PET_PRI_SPT_S1_D/RWTC.json . The web search index surfaced newer dates, but direct JSON schema and production HTTP response were not readable during this session. EIA permits reuse of government data with attribution (https://www.eia.gov/about/copyrights_reuse.php); third-party licensed data are excluded. The candidate exact WTI link is only probed by the opt-in acceptance suite, with bounded bytes, no key and no redirect. Do not admit or substitute it until actual JSON schema, dates, source rights and runtime coverage are verified. No changes to the three-day stale threshold or Yahoo opt-in. The existing FRED parser now rejects conflicting duplicate observations, future dates and nonpositive values (the current positive-price application policy, not a general historical rule).


## 2026-12-23 — independent actual energy acceptance
Exact Windows run 51268325513: Brent, WTI and Henry Hub each reported 2026-12-15 (8.3 days stale); official EIA WTI JSON discovery returned HTTP 403 text/html. No endpoint added to production, no bypass, no freshness threshold relaxation or spot/futures substitution. Metals were approximately 12 seconds old; Athens/Patras Open-Meteo 5.4 minutes old; forecast/map passed. The four live failures remain visible. Deterministic PASS 34 Windows run 51269519235 passed 984 Core + 172 Plugin tests; PASS 32 installer run 51263384326 passed all 11 jobs. These are separate candidates and evidence classes.


## 2026-12-23 — energy public reference and market presentation
EIA's newer petroleum table (https://www.eia.gov/petroleum/prices/table.php?period=D&show_by=12_series&table_key=PET_PRI_SPT_S1_D) explicitly credits Refinitiv and its Today in Energy daily snapshot credits Refinitiv/CME/SNL/AAA (https://www.eia.gov/todayinenergy/prices.php). The indexed table showed newer oil observations (2026-12-21), but direct HTTP from the development container was unavailable and the earlier WTI JSON probe returned 403. EIA reuse policy https://www.eia.gov/about/copyrights_reuse.php excludes protected third-party materials. Keep the newer daily snapshot link-only, no automatic scrape, no credentials or copied values. Existing FRED/EIA statistical series remain the production owner; historical API registration is free but does not guarantee newer spot data. Harden EIA history parser and one-hour attempt reservation, carry actual source identity and retained state, show all enabled instruments (including unavailable) in the existing heatmap. No threshold relaxation; no spot/futures substitution. Requirements 23–25 remain blocked on verified and lawful timely source coverage, not on visual labels. No new live acceptance started; owner orders grouped final certification.


## 2026-12-23 — spot history identity and source integrity
Built-in energy and metals now use `spot:energy:<code>` and `spot:metals:<code>` history keys. Earlier bare keys may combine Yahoo futures and spot observations; retain the data physically, exclude those ambiguous keys from implicit chart selection and do not migrate them into the new keys. The existing FRED/EIA refresh records published daily closes (not OHLC) under the spot key, without additional network calls. FRED is preferred for overlapping dates within a successful refresh; EIA fills later dates, or provides its own official history when FRED fails. Prior observations remain dated even if the latest source is stale. Yahoo's existing optional history backfill skips built-in commodity instruments; users explicitly configuring Yahoo contracts retain their own contract history. A Yahoo live snapshot requires the actual provider price and timestamp, never a clock-generated timestamp. This does not resolve current spot-source timeliness (23–25).


## 2026-12-23 — explicit corporate-action return history (local import)
The comparison page now distinguishes ordinary stored price changes from split-adjusted price returns and gross dividend-reinvested returns. The latter modes accept only a user-confirmed JSON history with explicitly unadjusted prices, identity, currency, source and complete action coverage for the stated observed session endpoints. No automatic corporate-action coverage is inferred from dividend announcements or the economic calendar. Each effective session has at most one consolidated action; split ratio is new shares per old share, dividend per post-split share in the same currency. An action must coincide with an observed session after the baseline. Source history is stored in the existing configuration and does not change ordinary price candles. Gross reinvestment at the ex-date close excludes tax, fees and FX. Cross-instrument comparison computes each full index first, then aligns actual common dates. Example fixture (illustrative, not market data):

```json
{"InstrumentKey":"Athens|XATH|EXAMPLE","Label":"Example","Currency":"EUR","Source":"User's verified statement","PriceBasis":"unadjusted","CompleteCorporateActions":true,"CoverageStart":"2020-01-06","CoverageEnd":"2020-01-08","Prices":[{"Day":"2020-01-06","Close":100},{"Day":"2020-01-07","Close":50},{"Day":"2020-01-08","Close":45}],"Actions":[{"Day":"2020-01-07","SplitRatio":2,"CashDividend":0},{"Day":"2020-01-08","SplitRatio":1,"CashDividend":5}]}
```
The importer attests the actual source and completeness; this is not independently verified coverage or an automatic free corporate-action feed. Bounds: 1 MB per file, 40 instruments, 400 observations/actions each. Existing position/ledger remains unchanged.


## 2026-12-23 — ledger return and EIA bulk discovery
Ledger TWR remains an end-of-session cash-flow approximation. An imported corporate history can support splits only if it matches the actual ledger instrument/currency and the recorded split ratio on the effective trading date. Gross corporate dividends are never inserted into personal cash flows; actual ledger entries determine received amounts. Missing prices, conflicting dates, mismatched corporate actions, oversells and mixed identity are unavailable rather than estimated. Historical allocation shows the individual observation date.
EIA documents keyless full-dataset ZIP distributions (https://www.eia.gov/opendata/v1/bulkfiles.php; https://www.eia.gov/opendata/register.php), with a daily manifest and per-series source/copyright metadata. Direct manifest retrieval was not available in the research tool. The distribution is not proven fresher than current FRED/EIA statistical series and the entire petroleum/natural-gas archives are not proportionate to hourly polling of three benchmarks. The newer Today in Energy daily snapshot expressly credits third-party republished data (https://www.eia.gov/todayinenergy/prices.php). Do not admit bulk downloads or daily snapshot scraping without verified actual dates, rights and resource budget. Keep 23–25 open.

## 2026-12-23 — SmarterDividends rolling date window

The provider's current single-day API documentation (https://smarterdividends.com/docs/ex-dividend and https://smarterdividends.com/docs/rate-limits) restricts keyless access to the inclusive UTC range from seven days ago through thirty days ahead. The earlier live fixture fixed on 2026-12-01 is outside that window on 2026-12-23; the two actual HTTP 403 responses may result from this, but their exact server reason was not established. The application date picker and request admission now use the same window, the automatic date selection uses UTC, and the live test uses one recent weekday instead of a fixed old date. No retries after refusal, no weakening of the nonempty/declared assertions, no new data source. The terms dated 2026-12-08 (https://smarterdividends.com/terms) restrict free access to personal non-commercial research; commercial redistribution requires separate permission. Keep attribution and local-only use, no bundled data or paid fallback. Public distribution rights for the data remain unverified. A valid in-window request must still be verified on GitVM; market holidays can legitimately return no declared rows.
