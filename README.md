# Blazor Weather App

A local .NET 11 Blazor dashboard for current weather, historical daily comparisons, and monthly weather summaries in Germany. Observations come from [Bright Sky](https://brightsky.dev/docs/), which serves [Deutscher Wetterdienst (DWD)](https://www.dwd.de/) open data. The application is [MIT licensed](LICENSE.txt). GitHub Actions builds and tests the code; it does not deploy or publish a running app.

![Weather dashboard](docs/weather-dashboard.png)

## Run locally

Install the .NET 11 SDK. Configure a valid Syncfusion license outside the repository:

```powershell
dotnet user-secrets set "Syncfusion:LicenseKey" "YOUR_LICENSE_KEY" --project .\Server\Server.csproj
dotnet run --project .\Server\Server.csproj
```

A missing Syncfusion license produces a startup warning and can show a component license banner. User secrets apply in Development; `SYNCFUSION_LICENSE_KEY` is also supported as an environment variable.

Choose **System**, **Light**, or **Dark** under the dashboard title. System follows your device as its appearance changes. The browser remembers an explicit choice across visits when local storage is available. Switching themes keeps the current station, chart month, and visible series.

Select a searchable station to load its data, or enter coordinates and press Refresh. Decimal points and commas are accepted. **Use my location** requests browser permission only when pressed, then sends the rounded coordinates to Bright Sky. Geolocation requires HTTPS or localhost. Lookup has a 15-second application deadline; manual controls remain available, and a manual edit cancels the pending lookup. Each weather section appears as soon as its request finishes.

On phones, **Summary month** starts at the current month and shows the complete set of measures vertically, including an annual-summary option. **Compare all months** opens the full table. Larger screens show that comparison directly, grouped into daily averages, temperature extremes and monthly totals. The annual column uses a neutral background rather than the monthly color scale.

Daily temperature and precipitation use separate plots with matching day ticks. The four legend buttons show or hide their corresponding series and work with touch and keyboard. **View chart values as a table** keeps the full numeric readings available. A plot-rendering failure offers a local retry while the table and other dashboard controls remain available; a new month also resets the failed plot.

## Data and periods

- All calendar dates and timestamps use **Europe/Berlin**, independently of the server's time zone. Numbers and labels use English (`en-GB`).
- Daily comparisons request up to 20 previous years and exclude today. On 29 February, the comparison uses 28 February in non-leap years and explains the substitution.
- Monthly comparisons use up to 20 completed months of the same calendar month. Incomplete current months are excluded. Navigation stops at the current month and uses the dashboard's loaded coordinates.
- The monthly summary uses **five completed calendar years**, with its exact period displayed. It is a recent summary, not a 30-year climate normal.
- Bright Sky's public archive starts in 2010. Actual sample counts can be smaller than the configured lookback. Missing observations remain missing; records describe the available sample. Temperature, rain, and sunshine are retained independently. Accumulations at midnight belong to the preceding day; expected hourly coverage accounts for 23- and 25-hour daylight-saving days.
- Rain and sunshine totals include only complete months; their daily comparisons include only complete days. Bright Sky's older archive has null sunshine readings at night. A present null contributes zero only when a conservative solar-position calculation puts the entire preceding hour below the horizon at the sunshine source's coordinates. Missing daytime readings, absent rows, and nulls without source coordinates remain unknown. Each daily measure shows its contributing sample count; expand **Observation coverage** for hourly percentages, observed years, and complete-month counts per measure. Incomplete coverage is flagged; missing values display `n/a` without units. Annual rain and sunshine sum the complete-month averages and require all twelve monthly values. Those averages may use different contributing years. Annual records use available observations.
- **Summer sunshine limitation:** before 2024, archived sunshine readings can be null in a fixed UTC window (readings ending at 21:00–02:00 UTC). At northern and western stations, the first missing interval (20:00–21:00 UTC) can overlap daylight in June/July, and in May in the far north. The app leaves these intervals unknown and excludes the affected days/months from sunshine averages. For example, List's June 2015 archive has no complete sunshine days, while Hamburg has only two. Summer sunshine in the five-year summary can therefore use only 2024–2025; the displayed coverage/sample counts show this smaller sample. The night-time inference does not restore all pre-2024 sunshine.
- Expand **Observation sources** to see stations supplying temperature, rain, or sunshine for each section's displayed dates, including relevant fallback stations. Nearby stations and availability can differ across dates.

## Configuration and request limits

`Server/appsettings.json` contains the `BrightSky` options, including default coordinates, station search centre/radius, `EarliestYear`, and the three lookback periods. Startup validates the settings.

Current observations are cached for five minutes and the filtered, deduplicated station-picker list for twelve hours. Historical ranges are reduced incrementally to daily summaries while reading the response and cached for thirty days. The dedicated cache has a limit of **20,000 summary/source units**. Concurrent misses for the same key share a fetch; unrelated keys have independent gates. Gates are removed when their last caller finishes, with at most 1,024 active keys. The lookup deadline starts before waiting for a cache gate. Raw hourly historical arrays and the raw station-source list are not retained. Valid empty results, including HTTP 404, are cached for sixty seconds; transient failures are not cached.

Without retries, a cold dashboard uses **1 + M + Y weather requests**: one current request, M distinct month ranges for daily/monthly comparisons, and Y completed calendar-year ranges for the monthly summary. A cold station picker adds one request. For the default initial month in October 2026, M is sixteen and Y is five, giving 22 weather requests. The count changes with the calendar, archive boundary, lookback settings, and selected month; each comparison's default lookback stops at twenty months. Empty monthly results share the cache too. Cached refreshes and month navigation spend no upstream permits.

The HTTP client negotiates compressed responses. One gate permits four concurrent fetches, with bounded queueing, and remains held through retries and response-body processing. Request timeouts cover cache waits, fetch queues, and bodies. Retries use jitter. The circuit breaker opens for thirty seconds when at least half its samples fail within thirty seconds, with a default minimum of eight attempts (or the process budget if lower). Local quota rejections never enter that sample. Each admitted outbound attempt, including retries, consumes both a **60-per-minute circuit budget** and a **120-per-minute process budget**; an open circuit can reject it before transmission. Incoming page/SignalR endpoint requests have a separate **60-per-minute client-IP limit**. These are capacity controls, not a guarantee that upstream service will always be available. Budgets and caches are local to each process; separate tabs have separate circuit budgets.

Local runs need no external proxy configuration; defaults trust loopback only. If a reverse proxy is added later, configure `ReverseProxy:KnownProxies` (individual IP addresses), `ReverseProxy:KnownNetworks` (CIDR networks), and `ReverseProxy:ForwardLimit` for its verified forwarding chain. Only those proxies' client IP/protocol headers are accepted, before IP limiting and CSP construction. The application's trust lists also apply when the hosting automatic-forwarding flag is enabled. See [Microsoft's proxy configuration guidance](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-11.0).

`GET /health` supplies a health-check endpoint. Static assets use `MapStaticAssets`. CSP names the application's `ws://` or `wss://` origin explicitly. Coordinate-bearing HTTP URL logs are disabled; API diagnostics record the endpoint name and error/status type. Remaining data and browser limitations are in [known issues](docs/known-issues.md).

## Build and test

```powershell
dotnet build .\BlazorWeatherApp.slnx -c Release
dotnet test .\BlazorWeatherApp.slnx -c Release
dotnet publish .\Server\Server.csproj -c Release -o .\artifacts\publish
```

The server lives in `Server/`; `Server.Tests/` contains deterministic service, cache, transport, pipeline, browser-bootstrap, incremental-reader, state, and bUnit component tests. Archive sunshine tests use committed October and June Bright Sky responses containing real nulls, including List's summer daylight gap; the suite makes no live weather requests. Vendor component tests share a collection because Syncfusion's font cache is static. The CI workflow builds and tests the XML solution. [Known issues](docs/known-issues.md) tracks current limitations.

The component stylesheet is generated from the vendor's station-picker dependencies and committed as `Server/wwwroot/css/syncfusion.css`; normal .NET builds do not require Node. To regenerate it after changing `styles/syncfusion.scss` or upgrading Syncfusion, keep the npm theme version aligned with `Server.csproj`, then run:

```powershell
npm ci --ignore-scripts
npm run build:styles
```
