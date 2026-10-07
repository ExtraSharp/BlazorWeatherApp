# Independent review and fixes

> Follow-up functional review: [independent findings from 7 October 2026](independent-review-2026-10-07.md) document unresolved incoming-rate, geolocation, upstream-budget and observation-coverage defects, plus corrections to the earlier loading claims. The inventory below records the previous repairs, not a conclusion that all functional issues are resolved.

> Display assessment correction: the later [display audit](display-audit.md) superseded this report's original **15/20 · Good** UI rating with a pre-repair **10/20** assessment. Those eight display findings have since been addressed; [repair evidence and validation](display-fixes.md) describe the current implementation. The functional fix inventory remains separate from that display assessment.

Reviewed 7 October 2026 using Impeccable's audit, hardening, and polish guidance. Scope: verify the supplied findings against code, correct confirmed defects, and preserve the existing dashboard's Montserrat/blue visual identity. This is a scoped repair, not a visual redesign.

## Implementation integrity

The initial implementation had reproducible data and state failures: null temperatures became zero, incomplete periods entered averages, empty months contaminated annual records, server time zones changed calendar boundaries, and current-weather failures suppressed valid historical sections. These are fixed, with regression coverage. The review also identified lost interval measurements when temperature was null, rain/sunshine assigned to the wrong midnight interval, ignored fallback station IDs, an unloaded scoped stylesheet exposing the template error bar, and missing protection while HTTP bodies were being deserialized. These are fixed too.

## Supplied findings

| # | Disposition |
|---|---|
| 1 | Correct `rain` mapping; map all documented conditions; ship missing SVG assets and an unknown-condition fallback. |
| 2 | Ignore missing/nonfinite temperature readings; retain other measurements from those hours. |
| 3 | Exclude today, incomplete comparison months, and the current calendar year from recent annual summaries. |
| 4 | Absent months remain null. Annual records use available months; annual totals and means require all twelve. |
| 5 | Request `tz=Europe/Berlin`, deserialize offsets, and use Berlin dates/time formatting throughout. DST regression tests included. |
| 6 | Explicit loading/empty/error states; validate before loading; preserve visible data on validation or load failure. |
| 7 | Keep station errors independent from dashboard errors. |
| 8 | Load sections independently and concurrently; retain successful sections when others fail. |
| 9 | Match the actual anniversary for each year, including the stated 28 February fallback. |
| 10 | Disable and reject navigation beyond the current month. |
| 11 | Store loaded coordinates separately from pending input; use them for month navigation. |
| 12 | Artifact actions v4, Azure login v2, webapps-deploy v3; remove include-prerelease; update renamed project path. |
| 13 | Log a startup warning for a missing Syncfusion license and document production configuration. |
| 14 | Standard HTTP resilience with jittered retries/circuit breaking; four concurrent full-body fetches, bounded queues, parallel current conditions, shared monthly observations. |
| 15 | Dedicated size-limited processed-summary cache, thirty-day historical expiry, normalized coordinate keys, process and circuit request budgets. |
| 16 | Coalesce cache misses with fixed semaphore stripes. HybridCache was considered; a dedicated cache supplies explicit size limits without an unbounded lock dictionary. |
| 17 | Start station loading and dashboard loading together. |
| 18 | Prerender the shell immediately; start fetching only after the interactive render to avoid duplicate prerender requests. Remove the nested render mode. |
| 19 | Label the exact five complete years and explain that this is a recent summary rather than a climate normal. |
| 20 | Show main/fallback historical station attribution per section, with an explanation of station changes. |
| 21 | Add linked Bright Sky/DWD attribution to the footer and README. |
| 22 | Empty historical data renders an empty state, never fabricated temperatures or record years. |
| 23 | Name all chart series and add °C/mm units. Provide a semantic chart-values table and distinguish line styles. |
| 24 | Filter station names, track selection from coordinates, and refresh immediately on station selection. |
| 25 | Link labels to inputs, add decimal input hints and form submission, accept commas, describe ranges/errors, and provide an explicit station accessible name. |
| 26 | Use a fluid chart width and CSS; remove the viewport JavaScript round trip. |
| 27 | Keep one timestamp in the header, including its date and Berlin zone. |
| 28 | Generate checked asset paths from the mapped condition and supply a default asset. |
| 29 | Fixed en-GB localization and explicit formatting independent of host culture. |
| 30 | Replace development-template error copy with recovery guidance and a request ID. |
| 31 | Correct MIT attribution and license placeholders. |
| 32 | Replace the multipurpose WeatherDataModel with focused daily, historical, climate, chart, and series models; use doubles and offset timestamps. |
| 33 | Move counts, archive start, defaults, station centre/radius, and request/cache budgets into validated BrightSkyOptions. |
| 34 | Remove dead configuration, output-copy entries, unused icon fonts, ToggleButton, redundant station-name handling, and the obsolete HeatMap dependency/scripts. |
| 35 | Rename Charts/ to Server/, put imports before namespaces, and use range start/endExclusive naming. |
| 36 | Keep only the .slnx solution and update references. |
| 37 | Ignore .idea/ while preserving the user's local IDE files. |
| 38 | MapStaticAssets, a health endpoint, content-type/referrer/permissions headers, and a compatible CSP. |
| 39 | Add regression and bUnit coverage; 43 tests pass. Retain xUnit v2 because migration is optional and adds no bug fix. |
| 40 | Document DWD/Bright Sky, license secrets, periods/limits, and location behavior; add a real screenshot and implement explicit geolocation with denial recovery. |

## UI audit

| Dimension | Score | Evidence and remaining limit |
|---|---|---|
| Accessibility | 3/4 | Associated labels, live errors, visible focus, 44px buttons, semantic tables and chart values; a full assistive-technology certification was not performed. |
| Performance | 3/4 | Shared processed data, bounded body concurrency and cache, smaller heatmap implementation; cold historical loads still require several upstream requests. |
| Responsive design | 3/4 | Verified desktop and 390px mobile layouts without page overflow; wide tabular data uses intentional horizontal scrolling. |
| Theming | 3/4 | Preserved and reused the incumbent palette/tokens, improved muted text contrast; one established light theme remains. |
| Implementation integrity | 3/4 | Data, navigation, load states and source explanations agree; third-party chart/runtime and deployment configuration remain operational dependencies. |
| Total | **15/20 · Good** | Scoped repairs completed; no remaining verified blocking UI issue. |

Highest-priority initial findings were **P1** data errors in `WeatherService` (missing temperatures, partial periods and calendar boundaries), **P1** lost dashboard/error state in `Index` and `WeatherDashboardService`, and **P1** unbounded upstream/cache load in `ApiService`. The missing input associations and keyboard chart/table paths were **P1** accessibility gaps (WCAG 1.3.1, 2.1.1 and 3.3.2). The broken deployment workflow was a release blocker. The fix inventory above records their resulting behavior; the remaining limitations below are explicit rather than unresolved implementations.

Preserved the established palette and typography. Repaired heading levels, form labels, focus indicators, touch target sizes, numeric alignment, narrow layouts, error recovery, and data/source explanations. The monthly summary is now a native semantic table with the existing temperature/rain/sunshine colour meanings, sticky row headings, and a keyboard-focusable horizontal scroll region. Chart animations are disabled, and the chart has an accessible values table.

The one required mechanical Impeccable detector pass reported only two font-choice warnings about the existing Montserrat family. They are intentional exceptions: replacing the font would exceed a scoped bug fix. No other detector findings were returned. Missing PRODUCT.md/DESIGN.md did not block this repair because the skill permits scoped fixes using incumbent code as context.

## Verification and limits

- Release solution build: zero warnings and errors.
- 43 deterministic tests: icons, missing readings, Berlin midnight/DST, leap-day fallback, completed periods, empty climate months, isolated failures, numeric day ordering, normalized/coalesced cache keys, bounded cache entries, cancellation, request/circuit budgets, full-body concurrency, fallback stations, input state, and component loading/error/empty/table behavior.
- Release publish succeeded. The published production app served its prerendered shell, `/health`, scoped CSS, chart script, and new icons. Security headers were present; missing production license configuration emitted the intended warning.
- Live browser checks use Bright Sky data and cover invalid-coordinate recovery, retained observations, station labeling, month navigation with edited pending coordinates, and desktop/mobile layouts.
- At a 390px viewport, the document is 375px wide and the chart 317px wide, with 44px buttons. After returning to desktop, the chart container and SVG both resize to 1002px. The Blazor error bar stays hidden; correcting a coordinate clears its validation message. Saved screenshots are `weather-dashboard.png` and `weather-mobile.png` beside this report.
- NuGet audit found no vulnerable direct or transitive packages.
- Repository whitespace checks pass. The Azure workflow itself cannot be proven without an actual authorized GitHub/Azure run; no deployment was performed.

The cache and budgets are local to one server process. Multi-instance deployment needs coordinated budgets/cache or conservative per-instance settings. Fixed lock stripes can serialize unrelated keys that collide, trading some cold-load concurrency for bounded lock storage. The CSP retains inline script/style and dynamic script compilation for Syncfusion; it is a compatibility baseline, not a strict nonce-based policy. The five-year period is intentionally labeled rather than extended to a scientifically unsupported thirty-year normal. Geolocation requires the user's browser permission and a secure context; actual user coordinates were not accessed during testing.

References used to verify external behavior: [Bright Sky API](https://brightsky.dev/docs/), [its timestamp and time-zone parameters](https://github.com/jdemaeyer/brightsky/blob/master/brightsky/web/params.py), [weather fields and interval semantics](https://github.com/jdemaeyer/brightsky/blob/master/brightsky/web/models.py), [Microsoft HTTP resilience](https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience), [GitHub artifact actions](https://github.com/actions/upload-artifact), and [Azure deployment actions](https://github.com/Azure/webapps-deploy).

