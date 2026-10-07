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

Select a searchable station to load its data, or enter coordinates and press Refresh. Decimal points and commas are accepted. **Use my location** requests browser permission only when pressed, then sends the rounded coordinates to Bright Sky. Geolocation requires HTTPS or localhost; denial leaves manual location selection available.

On phones, **Summary month** shows the complete set of monthly measures vertically, including an annual-summary option. **Compare all months** opens the full table. Larger screens show that comparison directly, grouped into daily averages, temperature extremes and monthly totals. The annual column uses a neutral background rather than the monthly color scale.

Daily temperature and precipitation use separate plots with matching day ticks. The four legend buttons show or hide their corresponding series and work with touch and keyboard. **View chart values as a table** keeps the full numeric readings available.

## Data and periods

- All calendar dates and timestamps use **Europe/Berlin**, independently of the server's time zone. Numbers and labels use English (`en-GB`).
- Daily comparisons request up to 20 previous years and exclude today. On 29 February, the comparison uses 28 February in non-leap years and explains the substitution.
- Monthly comparisons use up to 20 completed months of the same calendar month. Incomplete current months are excluded. Navigation stops at the current month and uses the dashboard's loaded coordinates.
- The monthly summary uses **five completed calendar years**, with its exact period displayed. It is a recent summary, not a 30-year climate normal.
- Bright Sky's public archive starts in 2010. Actual sample counts can be smaller than the configured lookback. Missing observations remain missing; records describe the available sample. Daily temperature statistics use days with temperature readings; rain and sunshine total the available interval readings for those days. The midnight interval belongs to the preceding day.
- Expand **Observation sources** to see main and fallback stations used by each historical section. Nearby stations and availability can differ across dates. Annual means/totals are omitted when months are missing; annual records use observed months.

## Configuration and request limits

`Server/appsettings.json` contains the `BrightSky` options, including default coordinates, station search centre/radius, `EarliestYear`, and the three lookback periods. Startup validates the settings.

Current observations are cached for five minutes and station data for twelve hours. Historical ranges are reduced to daily summaries and cached for thirty days. The dedicated cache has a limit of **20,000 summary/source units** and fixed lock stripes to coalesce concurrent misses. Raw hourly historical payloads are not cached.

Cold loads share monthly observations between the daily comparison and the chart: with the default 2010 archive boundary in October 2026, this is 22 weather requests plus one station-list request. Four requests at most read or deserialize bodies concurrently; queues are bounded. Retries use jitter and a circuit breaker. Request timeouts also cover queueing and response bodies. Defaults allow 120 upstream attempts per process per minute, six load/navigation actions per Blazor circuit per minute, and 60 incoming page/SignalR endpoint requests per process per minute. These limits also protect component events that bypass HTTP middleware. Multi-instance deployments have separate caches and budgets; adjust the settings for their combined load.

`GET /health` supplies the Azure health-check endpoint. Static assets use `MapStaticAssets`. Security headers include a Syncfusion-compatible CSP; its inline-script/style and dynamic-script exceptions are documented in [the review](docs/review.md).

## Build and test

```powershell
dotnet build .\BlazorWeatherApp.slnx -c Release
dotnet test .\BlazorWeatherApp.slnx -c Release
dotnet publish .\Server\Server.csproj -c Release -o .\artifacts\publish
```

The server lives in `Server/`; `Server.Tests/` contains deterministic service, cache, state, and bUnit component regression tests. The deployment workflow builds and tests the XML solution before publishing to Azure. See [the independent review and fix inventory](docs/review.md).

The component stylesheet is generated from the vendor's station-picker dependencies and committed as `Server/wwwroot/css/syncfusion.css`; normal .NET builds do not require Node. To regenerate it after changing `styles/syncfusion.scss` or upgrading Syncfusion, keep the npm theme version aligned with `Server.csproj`, then run:

```powershell
npm ci --ignore-scripts
npm run build:styles
```
