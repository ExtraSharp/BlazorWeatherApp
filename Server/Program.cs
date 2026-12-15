using System.Threading.RateLimiting;
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Http.Resilience;
using Polly;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSyncfusionBlazor();
builder.Services.AddOptions<BrightSkyOptions>()
    .Bind(builder.Configuration.GetSection(BrightSkyOptions.SectionName))
    .Validate(options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http", "BrightSky BaseUrl must be an HTTP URL.")
    .Validate(options => options.HistoricalYears is > 0 and <= 30 && options.MonthlyYears is > 0 and <= 30 && options.ClimateYears is > 0 and <= 30, "Weather periods must be 1–30 years.")
    .Validate(options => options.MaxConcurrentRequests is > 0 and <= 16 && options.RequestsPerMinute > 1 &&
        options.ClientRequestsPerMinute > 0 && options.ClientRequestsPerMinute < options.RequestsPerMinute, "The circuit request budget must be positive and below the shared budget.")
    .Validate(options => options.CacheSizeLimit >= 1000 && options.PastPeriodCacheDays > 0 && options.CurrentWeatherCacheMinutes > 0 && options.StationCacheHours > 0 && options.NegativeCacheSeconds is > 0 and <= 600, "Cache limits and lifetimes must be positive; no-data caching is limited to ten minutes.")
    .Validate(options => options.RequestTimeoutSeconds is >= 10 and <= 120 && options.EarliestYear is >= 1900 and <= 9998 &&
        options.DefaultLatitude is >= -90 and <= 90 && options.DefaultLongitude is >= -180 and <= 180 &&
        options.StationSearchLatitude is >= -90 and <= 90 && options.StationSearchLongitude is >= -180 and <= 180 && options.StationSearchRadiusMetres > 0, "Weather coordinates and ranges must be valid.")
    .ValidateOnStart();
builder.Services.AddOptions<ReverseProxyOptions>()
    .Bind(builder.Configuration.GetSection(ReverseProxyOptions.SectionName))
    .Validate(options => options.ForwardLimit is > 0 and <= 10 &&
        options.KnownProxies.All(value => IPAddress.TryParse(value, out _)) &&
        options.KnownNetworks.All(value => System.Net.IPNetwork.TryParse(value, out var network) && network.PrefixLength > 0), "Configure explicit trusted proxy addresses or networks and a bounded forwarding chain.")
    .ValidateOnStart();
builder.Services.AddOptions<ForwardedHeadersOptions>().PostConfigure<IOptions<ReverseProxyOptions>>((headers, configured) =>
{
    var proxy = configured.Value;
    headers.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    headers.ForwardLimit = proxy.ForwardLimit;
    // The hosting ForwardedHeaders_Enabled flag clears these during ordinary configuration.
    // Restore explicit trust afterward, including for the automatically inserted middleware.
    headers.KnownProxies.Clear();
    headers.KnownIPNetworks.Clear();
    if (proxy.KnownProxies.Length + proxy.KnownNetworks.Length == 0)
    {
        var defaults = new ForwardedHeadersOptions();
        foreach (var address in defaults.KnownProxies) headers.KnownProxies.Add(address);
        foreach (var network in defaults.KnownIPNetworks) headers.KnownIPNetworks.Add(network);
        return;
    }
    foreach (var address in proxy.KnownProxies) headers.KnownProxies.Add(IPAddress.Parse(address));
    foreach (var network in proxy.KnownNetworks) headers.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
});
builder.Services.AddScoped<WeatherClientRequestBudget>();
builder.Services.AddSingleton<WeatherCache>();
builder.Services.AddSingleton<BrightSkyFetchGate>();
builder.Services.AddSingleton<BrightSkyRequestBudget>();
builder.Services.AddTransient<BrightSkyRequestHandler>();
var brightSkyClient = builder.Services.AddHttpClient<ApiService>((services, client) =>
{
    var settings = services.GetRequiredService<IOptions<BrightSkyOptions>>().Value;
    client.BaseAddress = new Uri(settings.BaseUrl);
    client.Timeout = Timeout.InfiniteTimeSpan;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
  .RemoveAllLoggers(); // Default HTTP logs include the coordinate-bearing query string.
brightSkyClient.AddResilienceHandler("weather", (pipeline, context) =>
{
    var weatherOptions = context.ServiceProvider.GetRequiredService<IOptions<BrightSkyOptions>>().Value;
    var retry = new HttpRetryStrategyOptions { MaxRetryAttempts = 2, UseJitter = true };
    retry.DisableForUnsafeHttpMethods();
    // The outer BrightSkyFetchGate bounds queueing, retries, and response-body processing.
    pipeline.AddTimeout(TimeSpan.FromSeconds(weatherOptions.RequestTimeoutSeconds)).AddRetry(retry);
});
brightSkyClient.AddHttpMessageHandler<BrightSkyRequestHandler>();
brightSkyClient.AddResilienceHandler("weather-upstream", (pipeline, context) =>
{
    var weatherOptions = context.ServiceProvider.GetRequiredService<IOptions<BrightSkyOptions>>().Value;
    // Only admitted upstream attempts enter this sample. Local budget rejections are outside it.
    pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
    {
        MinimumThroughput = Math.Min(8, weatherOptions.RequestsPerMinute), FailureRatio = 0.5,
        SamplingDuration = TimeSpan.FromSeconds(30), BreakDuration = TimeSpan.FromSeconds(30)
    }).AddTimeout(TimeSpan.FromSeconds(Math.Min(10, weatherOptions.RequestTimeoutSeconds)));
});
builder.Services.AddScoped<WeatherService>();
builder.Services.AddScoped<WeatherDashboardService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHealthChecks();
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.SetDefaultCulture("en-GB").AddSupportedCultures("en-GB").AddSupportedUICultures("en-GB");
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("page-loads", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown-client", _ => new()
        {
            PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true
        }));
});

var license = builder.Configuration["Syncfusion:LicenseKey"] ?? Environment.GetEnvironmentVariable("SYNCFUSION_LICENSE_KEY");
if (!string.IsNullOrWhiteSpace(license)) Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense(license);
var app = builder.Build();
app.UseForwardedHeaders();
if (string.IsNullOrWhiteSpace(license)) app.Logger.LogWarning("Syncfusion license key is missing. Set Syncfusion:LicenseKey or SYNCFUSION_LICENSE_KEY before deployment.");
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Permissions-Policy"] = "geolocation=(self), camera=(), microphone=()";
    // Syncfusion needs inline styles and dynamic script compilation; keep all scripts local.
    var websocketOrigin = $"{(context.Request.IsHttps ? "wss" : "ws")}://{context.Request.Host.ToUriComponent()}";
    context.Response.Headers["Content-Security-Policy"] = $"default-src 'self'; script-src 'self' 'unsafe-inline' 'unsafe-eval'; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src 'self' https://fonts.gstatic.com data:; img-src 'self' data:; connect-src 'self' {websocketOrigin}; object-src 'none'; base-uri 'self'; frame-ancestors 'none'; form-action 'self'";
    await next();
});
app.UseHttpsRedirection();
app.UseRequestLocalization();
app.UseRateLimiter();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapHealthChecks("/health");
app.MapRazorComponents<App>().AddInteractiveServerRenderMode().RequireRateLimiting("page-loads");
app.Run();

public partial class Program;
