using System.Threading.RateLimiting;

namespace Server;

// Hold the permit through response-body reading/deserialization, not just receipt of HTTP headers.
public sealed class BrightSkyFetchGate(IOptions<BrightSkyOptions> options) : IDisposable
{
    public ConcurrencyLimiter Limiter { get; } = new(new ConcurrencyLimiterOptions
    {
        PermitLimit = options.Value.MaxConcurrentRequests,
        QueueLimit = 128,
        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
    });
    public void Dispose() => Limiter.Dispose();
}
