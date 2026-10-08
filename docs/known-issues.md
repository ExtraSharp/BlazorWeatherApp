# Known issues and limits

Updated 8 October 2026. This file tracks current limitations; the regression tests below cover the repaired defects.

- **Deployment proxy configuration:** set the actual trusted proxy addresses/networks, forwarding depth, and public `AllowedHosts` before deploying. Otherwise a proxy's address can become the shared incoming-limit key. Configuration and Azure setting names are in the [README](../README.md#configuration-and-request-limits). The [framework's automatic-forwarding setup](https://github.com/dotnet/aspnetcore/blob/v10.0.0/src/DefaultBuilder/src/ForwardedHeadersOptionsSetup.cs) clears proxy trust during configuration; the application restores explicit or loopback trust afterward. Tests cover both flag states. The deployed App Service's OS, environment flag, and proxy addresses have not been inspected or changed.
- **Capacity across users and instances:** incoming limits use client IP, so clients behind the same NAT share that limit. Upstream budgets are per Blazor circuit plus a process ceiling; multiple tabs have separate circuit budgets. Caches and budgets are not coordinated across server instances. An authenticated-user identity or shared limiter would be needed for stronger cross-tab or cross-instance fairness.
- **Upstream coverage:** temperatures use available readings; records describe the sample. Incomplete rain/sunshine days and months are excluded from their averages/totals and coverage is shown explicitly. Older night-time sunshine nulls contribute zero only for present intervals whose source coordinates place the whole hour safely below the horizon. The [NOAA approximation](https://gml.noaa.gov/grad/solcalc/solareqns.PDF) uses a conservative −3° cutoff sampled every ten minutes; borderline intervals or missing coordinates remain unknown, as do daylight nulls and absent rows. Annual rain/sunshine sum complete-month averages, which can have different contributing years. This five-calendar-year summary is not a climate normal.
- **Browser and vendor compatibility:** live layout validation covers Chromium at 320, 390, 1024, and 1440 pixels, including contained comparison/coverage scrolling and series toggles. Firefox/Safari chart colors and assistive-technology behavior still need validation. Syncfusion requires CSP inline-script/style and dynamic-script exceptions; removing those requires a compatible vendor implementation. No production multi-circuit load benchmark or GC benchmark was performed.
- **Chart tooltip rendering:** resizing exposed invalid JSON from Syncfusion's tooltip renderer. Each plot now has an error boundary, a local retry, and recovery when a new month is loaded, so this rendering failure is contained within its plot. The full values table remains available. The vendor's underlying tooltip serialization defect still needs an upstream fix.

## Regression coverage

All regression tests are tracked in `Server.Tests`; none depends on ignored probes or live weather requests.

| Repair | Committed evidence |
|---|---|
| Client-IP isolation, trusted forwarding, attempt budgets, retries, negative caching, free cached navigation | [RequestIsolationTests](../Server.Tests/RequestIsolationTests.cs) |
| Explicit and default proxy trust with the hosting automatic-forwarding flag enabled | [ForwardedHeaderTrustTests](../Server.Tests/ForwardedHeaderTrustTests.cs) |
| Reachable circuit-breaker sampling, local quota rejection exclusion, valid no-data responses | [CircuitBreakerTests](../Server.Tests/CircuitBreakerTests.cs) |
| Independent cache-key coordination and a deadline beginning before factory work | [CacheCoordinationTests](../Server.Tests/CacheCoordinationTests.cs) |
| Geolocation deadline/cancellation behavior, manual edits, progressive rendering, late-load protection, station events | [IndexComponentTests](../Server.Tests/IndexComponentTests.cs) |
| Compression configuration, explicit WebSocket origin, coordinate log redaction | [TransportTests](../Server.Tests/TransportTests.cs) |
| Independent measures, hourly completeness, daylight-saving days, complete annual data | [ObservationCoverageTests](../Server.Tests/ObservationCoverageTests.cs) |
| Real archive night-time nulls, missing daylight values/rows, source coordinates, complete monthly sunshine | [ArchiveSunshineTests](../Server.Tests/ArchiveSunshineTests.cs), [solar position boundaries](../Server.Tests/SolarPositionTests.cs) |
| Only displayed measures' fallback stations and the daily comparison's selected dates | [SourceAttributionTests](../Server.Tests/SourceAttributionTests.cs) |
| Projected station caching and linguistic sorting | [StationCacheTests](../Server.Tests/StationCacheTests.cs) |
| Incremental JSON aggregation, fragmented reads, full yearly payload, malformed data and cancellation | [WeatherRangeReaderTests](../Server.Tests/WeatherRangeReaderTests.cs) |
| Missing-value formatting, per-measure sample counts, monthly summary controls, chart toggles and plot error recovery | [WeatherComponentTests](../Server.Tests/WeatherComponentTests.cs) |
| Station child-control scripts available before interactive startup | [BrowserBootstrapTests](../Server.Tests/BrowserBootstrapTests.cs) |

Run the commands in [Build and test](../README.md#build-and-test) to reproduce the checks.
