using System.Threading.RateLimiting;

namespace Server;

public sealed class BrightSkyRequestBudget(IOptions<BrightSkyOptions> options) : IDisposable
{
    public FixedWindowRateLimiter Limiter { get; } = new(new FixedWindowRateLimiterOptions
    {
        PermitLimit = options.Value.RequestsPerMinute,
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0,
        AutoReplenishment = true
    });
    public void Dispose() => Limiter.Dispose();
}

// Inside the resilience handler so retries also consume the upstream budget.
public sealed class BrightSkyRequestHandler(BrightSkyRequestBudget budget) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        using var lease = budget.Limiter.AttemptAcquire();
        if (!lease.IsAcquired)
            throw new WeatherRequestLimitException("The weather service is busy. Please try again in a minute.");
        return await base.SendAsync(request, token);
    }
}

public sealed class WeatherRequestLimitException(string message) : Exception(message);
