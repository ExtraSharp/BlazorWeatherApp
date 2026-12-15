using System.Threading.RateLimiting;

namespace Server;

// Created in the Blazor circuit scope, then carried on each request into the shared handler pipeline.
public sealed class WeatherClientRequestBudget(IOptions<BrightSkyOptions> options) : IDisposable
{
    public static readonly HttpRequestOptionsKey<WeatherClientRequestBudget> RequestKey = new("WeatherClientBudget");
    public FixedWindowRateLimiter Limiter { get; } = new(new FixedWindowRateLimiterOptions
    {
        PermitLimit = options.Value.ClientRequestsPerMinute,
        Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true
    });
    public void Dispose() => Limiter.Dispose();
}
