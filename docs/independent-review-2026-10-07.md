# Independent review — 7 October 2026

The pasted report identifies real defects. Three warrant P1 priority: the shared incoming limit, unhandled geolocation cancellation, and exhaustion of the shared upstream budget. Its cache and data-coverage concerns are also confirmed, but several proposed fixes and exact claims need qualification.

This review preserves the application code. It adds this report and isolated diagnostic probes under ignored `artifacts/independent-review/`. Existing uncommitted changes were preserved. Findings refer to the current `Server/` implementation rather than the former `Charts/` tree.

## Findings, ordered by priority

### R1 · P1 · One client can prevent other users opening or reconnecting to the dashboard

**Confirmed, including SignalR endpoint scope.** [Program.cs:51](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/Program.cs:51) creates a single fixed-window policy, and the convention at line 82 applies it to the Razor component and interactive-server endpoints. There is no client partition. This is an endpoint policy shared by all clients in one process, rather than a limiter on every URL.

On an isolated local server, one page request, one successful `/_blazor/negotiate` POST, an invalid hub request, and 57 further page requests consumed 60 permits. A second independent HTTP client then received **429** for `/`, negotiation, and the hub endpoint. `/health` and a static asset still returned **200**. The invalid hub request had returned 404 before the budget was exhausted, demonstrating that rejected/nonexistent connections also consume permits.

The report's roughly 20 initial visits per window is a reasonable estimate for page + negotiation + WebSocket setup, not a guaranteed visitor capacity. Transport choice, reconnects, and failed requests change the count. An established WebSocket does not consume an HTTP permit for every component event. The lockout lasts until the current window resets, not necessarily a full minute from the final request.

**Repair direction:** partition an incoming policy by a trustworthy client identity, with appropriate edge protection for anonymous traffic. If IP addresses are used behind a proxy, configure trusted forwarded headers before reading the address; do not trust arbitrary client-supplied headers. An intentional global emergency ceiling can be separate from the ordinary client limit. The framework's [fixed-window extension implementation](https://source.dot.net/Microsoft.AspNetCore.RateLimiting/RateLimiterOptionsExtensions.cs.html) confirms the shared policy key.

### R2 · P1 · Geolocation cancellation escapes the component event handler

**Confirmed.** [Index.razor.cs:137](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/Components/Pages/Index.razor.cs:137) awaits JS interop without a lifetime token or explicit application timeout. The only catch at line 143 handles `JSException`, which does not cover `OperationCanceledException`/`TaskCanceledException`.

A mock `IJSRuntime` returning a canceled task caused `UseCurrentLocation` to propagate `TaskCanceledException`; it set no user-facing error. The `finally` block clears `IsLocating`, but does not handle the exception. There is no interactive error boundary around this handler. Blazor's documented default interop timeout is one minute, and unhandled exceptions in component events can terminate the circuit. [Microsoft's error-handling documentation](https://learn.microsoft.com/en-us/aspnet/core/blazor/fundamentals/handle-errors?view=aspnetcore-10.0#javascript-interop) supports the timeout and circuit consequence.

The JS `timeout: 10000` is not a reliable application deadline while a permission request remains unanswered. Permission handling precedes acquisition in the [Geolocation specification](https://www.w3.org/TR/geolocation/#request-a-position). Independently of permission timing, cancellation and disconnects must be handled. `IsLocating` also participates in `IsBusy`, disabling manual coordinates, station selection, Refresh, and month navigation while the request is pending.

**Repair direction:** use a bounded interop call linked to component lifetime, handle cancellation separately from JS errors, and provide an escape from pending location lookup. If manual edits remain enabled, reject late geolocation results after a newer manual action. The review did not request the user's real location or run an actual permission-prompt timeout.

### R3 · P1 · Four no-data refreshes can exhaust the upstream budget for everyone

**Confirmed; the report undercounts the no-data case.** [WeatherService.cs:65](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/WeatherService.cs:65) rejects empty summaries from the cache. The lock in [WeatherCache.cs:19](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/WeatherCache.cs:19) only shares a successful result if it gets cached. Concurrent consumers of the same empty month therefore execute the factory again after acquiring the lock.

With the production 2010 boundary and an October 2026 clock:

- A cold load with data makes **22 weather requests**: one current request, 16 shared historical/chart months, and five climate years. Stations add a separate request when their cache is cold.
- A no-data response for every request makes **38 weather requests per refresh**: one current request, **32** month requests because the empty result is fetched twice, and five annual requests.
- Using the actual shared `BrightSkyRequestBudget` and default circuit action limit, four allowed refreshes reached cumulative admitted request counts **38, 76, 114, 120**. A subsequent request for a different location was rejected by the same budget.

This probe used immediate HTTP 404 responses and no retries; retryable failures or other users add cost. When only some ranges fail, `Combine` returns the remaining data with `IsPartial`; there is a visible warning, so the report should not imply that request failures are entirely hidden. When all ranges fail, the section becomes an error instead of a partial average. Successful responses with missing observations are a separate issue in R4.

**Repair direction:** briefly cache valid no-data outcomes, share in-flight empty outcomes, and allocate/request-account upstream work fairly per circuit or client. Keep a global budget as a final cap. Avoid caching transient failures for the long historical TTL. Six UI actions is not equivalent to an upstream budget of six requests.

### R4 · P2 · Incomplete observations are presented as monthly and annual totals

**Confirmed.** [WeatherService.cs:100](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/WeatherService.cs:100) discards an entire day when it has no valid temperature, including that day's valid precipitation and sunshine. Individual missing temperatures within a day are handled correctly; that earlier fix does not preserve a day with no temperature at all.

[BuildClimateChartData at line 117](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/WeatherService.cs:117) sums the available days without measuring daily or hourly coverage. `SumKnown` also produces a numeric total from partially missing interval measurements. `IsPartial` detects failed range requests, not missing observations in an HTTP 200 response. `SampleCount` counts contributing years, not their completeness, and is lost when climate summaries become the heat-map matrix.

Two deterministic examples reproduced the issue:

- A day containing 20mm of rain but no temperature was dropped. With another day containing 1mm, only **1mm of 21mm** survived aggregation.
- A successful response containing only one noon reading in each month produced a numeric **12mm annual total** with **`IsPartial = false`**, even though the sample had only twelve readings. Each month had one contributing year while the period subtitle still described five complete calendar years.

The “available observations” note is useful but does not quantify coverage or make a partial accumulation equivalent to a monthly total. The check that all twelve months exist prevents entirely absent months being totaled; it does not establish that any month is complete.

**Repair direction:** retain rain and sunshine independently of temperature availability, track expected/observed coverage per measure, and decide explicitly whether incomplete totals are suppressed or displayed with a coverage warning. Expected hourly coverage must account for Berlin daylight-saving days. Show actual sample coverage rather than only the requested calendar period.

### R5 · P2 · Cached browsing consumes the same small action budget as network refreshes

**Confirmed.** [WeatherDashboardService.cs:58](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/WeatherDashboardService.cs:58) charges the action limit before looking up cached month results. The initial dashboard load also consumes a permit.

After one initial load, five calls for an already cached comparison succeeded with **zero additional upstream requests**. The sixth cached call failed with “Too many refreshes.” Repeated calls for the same cached month isolate the problem; browsing uncached previous months additionally makes upstream requests. Thus “six Previous clicks” is accurate only when the initial load is in the same limiter window; six action permits is the underlying rule.

**Repair direction:** separate a reasonable UI-event safety limit from the budget charged for actual upstream work. A cache hit should not spend the scarce network budget. Do not remove all event limits merely because caching exists.

### R6 · P2 · Unprojected station sources consume most of the shared cache budget

**Confirmed; severity downgraded from the pasted report's High.** The configured live `/sources?lat=51.7&lon=10&max_dist=500000` response contained **11,313 sources** during this review. [ApiService.cs:40](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/ApiService.cs:40) charges **11,314 units**, or **56.57%** of the default 20,000-unit cache. The synop/station-ID projection contains **1,076 distinct stations**.

The report's approximately 2,400 units per complete location is plausible: five years contain about 1,826 daily summaries, and sixteen October periods contain 496, before entry/source overhead. That leaves capacity for roughly three complete locations alongside the station response. Actual residency depends on source counts, observation coverage, accesses and MemoryCache compaction. Frequent station re-fetches and an exact heap size were not measured; eviction is a performance risk, not a demonstrated application crash.

**Repair direction:** cache the picker projection, consider a separate station cache/budget, and size historical retention from measured traffic and memory. Simply assigning the raw 11k-source object a tiny artificial weight would defeat the intended capacity accounting. Raising the limit alone preserves unnecessary source retention.

### R7 · P2 · Cold climate loads transfer large uncompressed hourly responses

**Confirmed with qualifications.** A live Dresden request for 2025, including the midnight endpoint, returned **8,761 rows**, seven sources, and **5,913,363 bytes** of JSON. A request without compression transferred that same byte count. Five similarly sized years would be approximately **29.6MB / 28.2MiB**, before the monthly comparisons; this is an extrapolation, not a measurement of all five years.

The same request with compression transferred **332,098 bytes**. The HTTP client setup at [Program.cs:22](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/Program.cs:22) does not configure automatic decompression. This is a concrete optimization to investigate before replacing the aggregation pipeline.

The report's suggestion to “use streaming deserialization” needs correction: [ApiService.cs:66](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/ApiService.cs:66) already uses `GetFromJsonAsync`, which [deserializes from the response stream](https://source.dot.net/System.Net.Http.Json/System/Net/Http/Json/HttpClientJsonExtensions.cs.html). It still materializes the entire yearly `Weather[]`. Incremental observation-to-day aggregation could reduce that object graph; switching to another stream-based full-object deserializer would not.

[WeatherResponseModel.cs:30](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/Models/WeatherResponseModel.cs:30) initializes a fallback dictionary per observation. Allocation overhead is real, but fallback metadata also supports attribution and must not simply be discarded. Peak heap use and GC cost were not benchmarked. These downloads happen from the **server to Bright Sky**, not as 30MB of weather JSON sent to each browser.

### R8 · P2 · Current conditions wait for slower historical sections before appearing

**Additional confirmed finding; contradicts “each section loads on its own.”** [WeatherDashboardService.cs:34](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/WeatherDashboardService.cs:34) waits for all four sections, and [Index.razor.cs:69](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/Components/Pages/Index.razor.cs:69) applies only the resulting aggregate snapshot.

With delayed historical responses, current weather was already available in its cache while the dashboard task remained incomplete. The page cannot display that ready section because it has received no snapshot yet. Sections run concurrently and isolate failures, but do **not** render progressively. A slow history request can keep the current-weather loading state visible until the other sections complete or time out.

**Repair direction:** expose per-section completion/state updates, retaining the existing cancellation/version checks so late results cannot overwrite a newer location.

### R9 · P3 · Station ordering regresses for accented names

**Confirmed; severity downgraded from Medium.** [WeatherDashboardService.cs:22](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/Server/WeatherDashboardService.cs:22) uses `StringComparer.Ordinal`, which sorts initial Ä/Ö/Ü after ordinary Latin letters. The HEAD implementation in `Charts/WeatherDashboardService.cs` used `StringComparer.CurrentCulture`. Filtering still works, so this is an ordering defect rather than a broken station picker.

**Repair direction:** choose an explicit appropriate linguistic comparer; keep station-ID matching ordinal. Avoid depending on the deployment machine's unspecified culture.

## Remaining pasted observations

| Observation | Independent verdict |
|---|---|
| `n/a` followed by units | Confirmed output, P3 presentation choice. `n/a%` is awkward; it still correctly distinguishes missing from zero. Not a numerical-data defect. |
| Mobile summary defaults to January | Confirmed: the private month index starts at zero. Choosing the current month would improve context, but January is a valid intentional default; this is a UX recommendation. |
| “October 2026 · 2010–2025” | Confirmed ambiguity. 2026 is the navigation anchor, while the data uses completed October periods. The completed-month note is accurate. A month-only label or clearer comparison wording would reduce confusion. |
| Loading climate subtitle duplicates service logic | Confirmed P3 configuration edge case. Index line 85 ignores `EarliestYear` until a snapshot arrives; the service's period calculation respects it. Defaults currently produce matching text. |
| Two concurrency limiters do the same job | **Disputed as stated.** The resilience limiter operates on the HTTP handler pipeline; the outer fetch gate remains held through body deserialization and queueing. The response-body concurrency test verifies that distinction. Overlap can be reviewed, but removing the outer gate would lose a tested guarantee. |
| Resilience reads raw configuration rather than validated options | Confirmed implementation detail, not a demonstrated validation bypass. `ValidateOnStart` validates the same bound configuration. Reading `IOptions` would improve consistency and future maintainability. |
| Separate icon-extension list | Confirmed maintenance coupling, P3. Current mappings resolve to existing assets. Centralizing the path is reasonable; lowercase alt text itself is not an accessibility failure. “Unknown” could be clearer. |
| Broad WebSocket CSP; `'self'` is enough | Broad `ws:`/`wss:` permissions are confirmed. **The proposed fix is not universally safe:** same-host WebSocket matching for `'self'` varies between browsers. Use explicit approved WebSocket origins where needed and test reconnection. [Browser documentation](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Content-Security-Policy/connect-src) and the [CSP standards discussion](https://github.com/w3c/webappsec-csp/issues/7) document the caveat. No exploit was demonstrated. |
| Coordinates in Information/Warning logs | Confirmed by ApiService lines 70 and 75. Coordinates are normalized to two decimals before these URLs are constructed; they are not the original full-precision GPS values. Review retention/redaction and normal HttpClient logging as well. P2 if user-location retention is unintended. |
| `aria-label` on a plain legend `div` | Confirmed inappropriate naming on a generic container; visible legend text remains present. Use a named group or heading if a grouped accessible name is needed. P3, not proof the legend is unreadable. |
| Coordinate descriptions include rate-limit errors | Confirmed: both inputs describe the shared `coordinate-error` area. This is a confusing association rather than incorrect `aria-invalid`, which is limited to validation errors. Separate field validation from general action status. |
| Unused `GetHistoricalWeatherData` | Confirmed: no application callers found. Cleanup candidate, not a functional defect. |
| Firefox/Safari chart colors | **Unverified compatibility gap**, not a confirmed color bug. Earlier visual validation explicitly covered Chromium only. This review did not run Firefox or Safari. |
| No Program pipeline tests | Confirmed baseline gap. Existing tests cover the budget and fetch gate in isolation, but do not exercise option startup validation, incoming policy scope, CSP, or the complete resilience/retry/budget composition. The isolated HTTP probe in this review covers incoming policy scope, not that entire matrix. |
| No Index geolocation/station event tests | Confirmed baseline gap. Page-state and leaf-component tests do not invoke Index's event handlers. The cancellation probe exposes an uncovered path. |
| Tests use 2000 versus production 2010 | Confirmed fixture choice; **not itself a production bug**. It permits full twenty-year assertions. Add production-boundary cases rather than replacing all those fixtures. The supplemental request-count probes explicitly use 2010. |

## Earlier fixes independently checked

- Rain mapping/assets, nullable temperatures within a day, exclusion of the current anniversary/incomplete months, missing-month nulls and February 29 fallback remain implemented and covered by passing tests. Entire temperature-free days remain the R4 exception.
- Berlin date handling remains explicit. The measured annual endpoint included both `2025-01-01T00:00:00+01:00` and `2026-01-01T00:00:00+01:00`. Keeping the ending midnight for the preceding rainfall/sunshine interval while excluding it from the next day's temperature is correct; Bright Sky's [query implementation](https://github.com/jdemaeyer/brightsky/blob/master/brightsky/query.py) uses inclusive boundaries.
- Loaded coordinates remain separate from typed coordinates; navigation rejects future months. Network work starts in interactive `OnAfterRenderAsync`, avoiding duplicate prerender fetches.
- Section failure isolation remains implemented and tested. Progressive section display is not implemented, as R8 demonstrates.
- Size-bounded caching, resilience, a health endpoint, static asset mapping, a missing-license warning and CSP are present. Their presence does not resolve the operational problems above or establish comprehensive browser/accessibility conformance.

## Verification and limits

`dotnet test BlazorWeatherApp.slnx -c Release --no-restore` rebuilt the solution and passed **46/46 tests** with no build warnings/errors. Seven supplemental assertion-based probes passed, demonstrating both correct baseline behavior and the defects above. They reuse deterministic fixtures, set the archive boundary to 2010, and do not send 120 real requests to Bright Sky. The quota probe includes the actual request-budget handler but deliberately bypasses HTTP resilience so its no-retry costs are explicit.

The incoming limiter probe used a dedicated local server at `127.0.0.1:5297`, no browser circuit initialization, and no upstream weather fetches. That server was stopped afterward. Live measurements used public Dresden/default station-search coordinates. They establish station count, one annual payload and compression behavior on the review date; they do not establish exact five-year bytes, production traffic churn, heap size, or deployed Azure proxy behavior.

Diagnostic sources: [service probes](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/artifacts/independent-review/Program.cs), [probe project](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/artifacts/independent-review/ReviewProbes.csproj), and [isolated incoming-policy probe](C:/Users/felix.schneidenbach/source/repos/BlazorWeatherApp/artifacts/independent-review/pipeline-probe.ps1). Run the latter only against a fresh dedicated local server, since it intentionally consumes that process's incoming budget.

Suggested repair order: shared incoming policy and safe location cancellation; negative caching/fair upstream accounting; coverage-aware independent measurements; progressive section display and cache allocation; then copy, sorting, maintenance cleanup, and remaining browser coverage.
