using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Http.Resilience;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSyncfusionBlazor();
builder.Services.AddOptions<BrightSkyOptions>()
    .Bind(builder.Configuration.GetSection(BrightSkyOptions.SectionName))
    .Validate(options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http", "BrightSky BaseUrl must be an HTTP URL.")
    .Validate(options => options.HistoricalYears is > 0 and <= 30 && options.MonthlyYears is > 0 and <= 30 && options.ClimateYears is > 0 and <= 30, "Weather periods must be 1–30 years.")
    .Validate(options => options.MaxConcurrentRequests is > 0 and <= 16 && options.RequestsPerMinute > 0 && options.DashboardLoadsPerMinute > 0, "Request limits must be positive.")
    .Validate(options => options.CacheSizeLimit >= 1000 && options.PastPeriodCacheDays > 0 && options.CurrentWeatherCacheMinutes > 0 && options.StationCacheHours > 0, "Cache limits and lifetimes must be positive.")
    .Validate(options => options.RequestTimeoutSeconds is >= 10 and <= 120 && options.EarliestYear is >= 1900 and <= 9998 &&
        options.DefaultLatitude is >= -90 and <= 90 && options.DefaultLongitude is >= -180 and <= 180 &&
        options.StationSearchLatitude is >= -90 and <= 90 && options.StationSearchLongitude is >= -180 and <= 180 && options.StationSearchRadiusMetres > 0, "Weather coordinates and ranges must be valid.")
    .ValidateOnStart();
builder.Services.AddSingleton<WeatherCache>();
builder.Services.AddSingleton<BrightSkyFetchGate>();
builder.Services.AddSingleton<BrightSkyRequestBudget>();
builder.Services.AddTransient<BrightSkyRequestHandler>();
var brightSkyClient = builder.Services.AddHttpClient<ApiService>((services, client) =>
{
    var settings = services.GetRequiredService<IOptions<BrightSkyOptions>>().Value;
    client.BaseAddress = new Uri(settings.BaseUrl);
    client.Timeout = Timeout.InfiniteTimeSpan;
});
brightSkyClient.AddStandardResilienceHandler(settings =>
{
    var weatherOptions = builder.Configuration.GetSection(BrightSkyOptions.SectionName).Get<BrightSkyOptions>() ?? new();
    settings.RateLimiter.DefaultRateLimiterOptions.PermitLimit = weatherOptions.MaxConcurrentRequests;
    settings.RateLimiter.DefaultRateLimiterOptions.QueueLimit = 128;
    settings.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(weatherOptions.RequestTimeoutSeconds);
    settings.AttemptTimeout.Timeout = TimeSpan.FromSeconds(Math.Min(10, weatherOptions.RequestTimeoutSeconds));
    settings.Retry.MaxRetryAttempts = 2;
    settings.Retry.UseJitter = true;
    settings.Retry.DisableForUnsafeHttpMethods();
});
brightSkyClient.AddHttpMessageHandler<BrightSkyRequestHandler>();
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
    options.AddFixedWindowLimiter("page-loads", limiter =>
    {
        limiter.PermitLimit = 60; limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0; limiter.AutoReplenishment = true;
    });
});

var license = builder.Configuration["Syncfusion:LicenseKey"] ?? Environment.GetEnvironmentVariable("SYNCFUSION_LICENSE_KEY");
if (!string.IsNullOrWhiteSpace(license)) Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense(license);
var app = builder.Build();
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
    context.Response.Headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self' 'unsafe-inline' 'unsafe-eval'; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src 'self' https://fonts.gstatic.com data:; img-src 'self' data:; connect-src 'self' ws: wss:; object-src 'none'; base-uri 'self'; frame-ancestors 'none'; form-action 'self'";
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
