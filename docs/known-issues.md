# Known issues and limits

Updated 7 October 2026. The confirmed review defects are repaired. Historical reports and screenshots are available in Git history; this file tracks the current state.

- **Deployment proxy configuration:** set the actual trusted proxy addresses/networks, forwarding depth, and public `AllowedHosts` before deploying. Otherwise a proxy's address can become the shared incoming-limit key. Configuration and Azure setting names are in the [README](../README.md#configuration-and-request-limits). Deployment configuration has not been changed by this repair.
- **Capacity across users and instances:** incoming limits use client IP, so clients behind the same NAT share that limit. Upstream budgets are per Blazor circuit plus a process ceiling; multiple tabs have separate circuit budgets. Caches and budgets are not coordinated across server instances. An authenticated-user identity or shared limiter would be needed for stronger cross-tab or cross-instance fairness.
- **Upstream coverage:** temperatures use available readings; records describe the sample. Incomplete rain/sunshine days and months are excluded from their averages/totals and coverage is shown explicitly. Annual rain/sunshine sum complete-month averages, which can have different contributing years. This five-calendar-year summary is not a climate normal.
- **Browser and vendor compatibility:** live layout validation covers Chromium at 320, 390, 1024, and 1440 pixels, including contained comparison/coverage scrolling and series toggles. Firefox/Safari chart colors and assistive-technology behavior still need validation. Syncfusion requires CSP inline-script/style and dynamic-script exceptions; removing those requires a compatible vendor implementation. No production multi-circuit load benchmark or GC benchmark was performed.

## Regression coverage

The release suite has **94 passing tests**. All tests are tracked in `Server.Tests`; none depends on ignored probes or live weather responses.

| Repair | Committed evidence |
|---|---|
| Client-IP isolation, trusted forwarding, attempt budgets, retries, negative caching, free cached navigation | [RequestIsolationTests](../Server.Tests/RequestIsolationTests.cs) |
| Geolocation deadline/cancellation behavior, manual edits, progressive rendering, late-load protection, station events | [IndexComponentTests](../Server.Tests/IndexComponentTests.cs) |
| Compression configuration, explicit WebSocket origin, coordinate log redaction | [TransportTests](../Server.Tests/TransportTests.cs) |
| Independent measures, hourly completeness, daylight-saving days, complete annual data | [ObservationCoverageTests](../Server.Tests/ObservationCoverageTests.cs) |
| Projected station caching and linguistic sorting | [StationCacheTests](../Server.Tests/StationCacheTests.cs) |
| Incremental JSON aggregation, fragmented reads, full yearly payload, malformed data and cancellation | [WeatherRangeReaderTests](../Server.Tests/WeatherRangeReaderTests.cs) |
| Missing-value formatting, monthly summary controls and chart toggles | [WeatherComponentTests](../Server.Tests/WeatherComponentTests.cs) |
| Station child-control scripts available before interactive startup | [BrowserBootstrapTests](../Server.Tests/BrowserBootstrapTests.cs) |

Run the commands in [Build and test](../README.md#build-and-test) to reproduce the checks.
