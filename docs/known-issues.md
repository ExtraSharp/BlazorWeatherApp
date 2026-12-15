# Known issues and limits

Updated 15 December 2026. This file tracks current limitations; the regression tests below cover the repaired defects.

- **Local use:** the app is intended to run locally. CI builds and tests it without Azure login or deployment. Proxy trust defaults to loopback; no external proxy settings are needed for a direct local run. If a reverse proxy is introduced, configure its verified addresses/networks and forwarding depth as described in the [README](../README.md#configuration-and-request-limits).
- **Capacity across users and instances:** incoming limits use client IP, so clients behind the same NAT share that limit. Upstream budgets are per Blazor circuit plus a process ceiling; multiple tabs have separate circuit budgets. Caches and budgets are not coordinated across server instances. An authenticated-user identity or shared limiter would be needed for stronger cross-tab or cross-instance fairness.
- **Upstream coverage:** temperatures use available readings; records describe the sample. Incomplete rain/sunshine days and months are excluded from their averages/totals and coverage is shown explicitly. Older night-time sunshine nulls contribute zero only for present intervals whose source coordinates place the whole hour safely below the horizon. The [NOAA approximation](https://gml.noaa.gov/grad/solcalc/solareqns.PDF) uses a conservative −3° cutoff sampled every ten minutes; borderline intervals or missing coordinates remain unknown, as do daylight nulls and absent rows. Annual rain/sunshine sum complete-month averages, which can have different contributing years. This five-calendar-year summary is not a climate normal.
- **Pre-2024 summer sunshine:** the archive's fixed UTC null window can overlap sunset at northern/western stations. June/July days, and some May days in the far north, remain incomplete rather than having daylight nulls converted to zero. List's June 2015 sample has no complete sunshine days; Hamburg has 2/30. Their summer monthly averages can use only 2024–2025 despite a wider temperature/rain period. The UI explains the limitation and exposes each measure's contributing sample. A real June fixture preserves this behavior; the earlier night-time repair was not a complete restoration of archive sunshine.
- **Browser and vendor compatibility:** live layout validation covers Chromium at 320, 390, 1024, and 1440 pixels, including contained comparison/coverage scrolling and series toggles. Firefox/Safari chart colors and assistive-technology behavior still need validation. Syncfusion requires CSP inline-script/style and dynamic-script exceptions; removing those requires a compatible vendor implementation. No production multi-circuit load benchmark or GC benchmark was performed.
- **Chart tooltip rendering:** resizing with Syncfusion 33.1.44 could produce invalid tooltip JSON. The failure did not recur with 33.2.15 in Chromium at 320, 390, 1024, and 1440 pixels. Each plot still offers a local retry if rendering fails. Loading a new month resets the plot and the values table remains available.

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
| Real June null window overlapping daylight, excluded sunshine samples, and measured zero versus missing | [SummerSunshineCoverageTests](../Server.Tests/SummerSunshineCoverageTests.cs) |
| Only displayed measures' fallback stations and the daily comparison's selected dates | [SourceAttributionTests](../Server.Tests/SourceAttributionTests.cs) |
| Projected station caching and linguistic sorting | [StationCacheTests](../Server.Tests/StationCacheTests.cs) |
| Incremental JSON aggregation, fragmented reads, full yearly payload, malformed data and cancellation | [WeatherRangeReaderTests](../Server.Tests/WeatherRangeReaderTests.cs) |
| Missing-value formatting, per-measure sample counts, monthly summary controls, chart toggles and plot error recovery | [WeatherComponentTests](../Server.Tests/WeatherComponentTests.cs) |
| Theme initialization before styles load, prerendered theme controls, and station scripts before interactive startup | [BrowserBootstrapTests](../Server.Tests/BrowserBootstrapTests.cs) |

Run the commands in [Build and test](../README.md#build-and-test) to reproduce the checks.
