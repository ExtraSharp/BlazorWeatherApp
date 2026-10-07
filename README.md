# Blazor Weather App

[Live app](https://blazor-weather-app.azurewebsites.net/)

A .NET 10 Blazor dashboard for current weather, historical daily comparisons, and monthly weather summaries in Germany. Observations come from [Bright Sky](https://brightsky.dev/docs/), which serves [Deutscher Wetterdienst (DWD)](https://www.dwd.de/) open data. The application is [MIT licensed](LICENSE.txt).

![Weather dashboard](docs/weather-dashboard.png)

## Run locally

Install the .NET 10 SDK. Configure a valid Syncfusion license outside the repository:

```powershell
dotnet user-secrets set "Syncfusion:LicenseKey" "YOUR_LICENSE_KEY" --project .\Server\Server.csproj
dotnet run --project .\Server\Server.csproj
```

For Azure, set `Syncfusion__LicenseKey` in App Service application settings, or set `SYNCFUSION_LICENSE_KEY`. A missing license produces a startup warning; configure it before deploying to avoid the component license banner. User secrets apply only in Development.

Select a searchable station to load its data, or enter coordinates and press Refresh. Decimal points and commas are accepted. **Use my location** requests browser permission only when pressed, then sends the rounded coordinates to Bright Sky. Geolocation requires HTTPS or localhost. Lookup has a 15-second application deadline; manual controls remain available, and a manual edit cancels the pending lookup. Each weather section appears as soon as its request finishes.

On phones, **Summary month** starts at the current month and shows the complete set of measures vertically, including an annual-summary option. **Compare all months** opens the full table. Larger screens show that comparison directly, grouped into daily averages, temperature extremes and monthly totals. The annual column uses a neutral background rather than the monthly color scale.

Daily temperature and precipitation use separate plots with matching day ticks. The four legend buttons show or hide their corresponding series and work with touch and keyboard. **View chart values as a table** keeps the full numeric readings available.

## Data and periods

- All calendar dates and timestamps use **Europe/Berlin**, independently of the server's time zone. Numbers and labels use English (`en-GB`).
- Daily comparisons request up to 20 previous years and exclude today. On 29 February, the comparison uses 28 February in non-leap years and explains the substitution.
- Monthly comparisons use up to 20 completed months of the same calendar month. Incomplete current months are excluded. Navigation stops at the current month and uses the dashboard's loaded coordinates.
- The monthly summary uses **five completed calendar years**, with its exact period displayed. It is a recent summary, not a 30-year climate normal.
- Bright Sky's public archive starts in 2010. Actual sample counts can be smaller than the configured lookback. Missing observations remain missing; records describe the available sample. Temperature, rain, and sunshine are retained independently. Accumulations at midnight belong to the preceding day; expected hourly coverage accounts for 23- and 25-hour daylight-saving days.
- Rain and sunshine totals include only completely observed months; their daily comparisons include only completely observed days. Expand **Observation coverage** for hourly percentages, observed years, and complete-month counts per measure. Incomplete coverage is flagged; missing values display `n/a` without units. Annual rain and sunshine sum the complete-month averages and require all twelve monthly values. Those averages may use different contributing years. Annual records use available observations.
- Expand **Observation sources** to see main and fallback stations used by each historical section. Nearby stations and availability can differ across dates.

## Configuration and request limits

`Server/appsettings.json` contains the `BrightSky` options, including default coordinates, station search centre/radius, `EarliestYear`, and the three lookback periods. Startup validates the settings.

Current observations are cached for five minutes and the filtered, deduplicated station-picker list for twelve hours. Historical ranges are reduced incrementally to daily summaries while reading the response and cached for thirty days. The dedicated cache has a limit of **20,000 summary/source units** and fixed lock stripes to coalesce concurrent misses. Raw hourly historical arrays and the raw station-source list are not retained. Valid empty results, including HTTP 404, are cached for sixty seconds; transient failures are not cached.

With the default 2010 archive boundary in October 2026, a cold dashboard uses 22 weather requests plus one station-list request: one current request, sixteen shared historical/chart months, and five climate years. Empty results also share the monthly cache, fixing the former 38-request no-data case. This count assumes no retries. Cached refreshes and month navigation spend no upstream permits.

The HTTP client negotiates compressed responses. One outer gate permits four concurrent fetches and remains held through queueing, retries, and response-body processing; there is no redundant inner concurrency limiter. Retries use jitter and a circuit breaker. Request timeouts cover queues and bodies. Every actual upstream attempt, including retries, consumes both a **60-per-minute circuit budget** and a **120-per-minute process budget**. Incoming page/SignalR endpoint requests have a separate **60-per-minute client-IP limit**. These are capacity controls, not a guarantee that upstream service will always be available. Budgets and caches are local to each process; separate tabs have separate circuit budgets.

Behind Azure or another reverse proxy, configure `ReverseProxy:KnownProxies` (individual IP addresses), `ReverseProxy:KnownNetworks` (CIDR networks), and `ReverseProxy:ForwardLimit` for the actual trusted forwarding chain. For example, App Service settings use `ReverseProxy__KnownProxies__0`, `ReverseProxy__KnownNetworks__0`, and `ReverseProxy__ForwardLimit`. Obtain the trusted values from your deployment; no Azure address range is guessed or trusted globally. Only forwarded client IP/protocol headers from those proxies are accepted, before IP limiting and CSP construction. Defaults trust loopback only. Set `AllowedHosts` to the deployment's public hostnames. See [Microsoft's proxy configuration guidance](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0).

`GET /health` supplies the Azure health-check endpoint. Static assets use `MapStaticAssets`. CSP names the application's `ws://` or `wss://` origin explicitly. Coordinate-bearing HTTP URL logs are disabled; API diagnostics record the endpoint name and error/status type. Remaining deployment and browser limitations are in [known issues](docs/known-issues.md).

## Build and test

```powershell
dotnet build .\BlazorWeatherApp.slnx -c Release
dotnet test .\BlazorWeatherApp.slnx -c Release
dotnet publish .\Server\Server.csproj -c Release -o .\artifacts\publish
```

The server lives in `Server/`; `Server.Tests/` contains 94 deterministic service, cache, transport, pipeline, browser-bootstrap, incremental-reader, state, and bUnit component tests. The review reproductions are committed there as regression tests. Vendor component tests share a collection because Syncfusion's font cache is static. The deployment workflow builds and tests the XML solution before publishing to Azure. [Known issues](docs/known-issues.md) is the single current review document; earlier reports are preserved in Git history.

The component stylesheet is generated from the vendor's station-picker dependencies and committed as `Server/wwwroot/css/syncfusion.css`; normal .NET builds do not require Node. To regenerate it after changing `styles/syncfusion.scss` or upgrading Syncfusion, keep the npm theme version aligned with `Server.csproj`, then run:

```powershell
npm ci --ignore-scripts
npm run build:styles
```
