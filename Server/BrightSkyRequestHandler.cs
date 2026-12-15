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

// Inside retry handling but outside the breaker: retries consume permits, local denials don't enter its sample.
public sealed class BrightSkyRequestHandler(BrightSkyRequestBudget budget) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.Options.TryGetValue(WeatherClientRequestBudget.RequestKey, out var clientBudget))
        {
            using var clientLease = clientBudget.Limiter.AttemptAcquire();
            if (!clientLease.IsAcquired)
                throw new WeatherRequestLimitException("This session has reached its weather request limit. Cached months remain available; try new data again in a minute.");
        }
        using var lease = budget.Limiter.AttemptAcquire();
        if (!lease.IsAcquired)
            throw new WeatherRequestLimitException("The weather service is busy. Please try again in a minute.");
        return await base.SendAsync(request, token);
    }
}

public sealed class WeatherRequestLimitException(string message) : Exception(message);
