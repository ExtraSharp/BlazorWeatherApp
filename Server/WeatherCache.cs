namespace Server;

// One size unit per summary/source; hourly historical payloads are never retained.
// Active keys share their own gate; unrelated locations never wait on a hash collision.
public sealed class WeatherCache(IOptions<BrightSkyOptions> options) : IDisposable
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = options.Value.CacheSizeLimit });
    private readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(options.Value.RequestTimeoutSeconds);
    private readonly object _poolLock = new();
    private readonly Dictionary<string, KeyGate> _gates = new(StringComparer.Ordinal);
    private const int MaximumActiveKeys = 1024;
    private bool _disposed;

    private sealed class KeyGate
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int Users { get; set; }
    }

    public async Task<T?> GetOrCreateAsync<T>(string key, TimeSpan duration,
        Func<CancellationToken, Task<T?>> factory, Func<T, int> size, CancellationToken token,
        Func<T, bool>? shouldCache = null, Func<T, TimeSpan>? cacheDuration = null) where T : class
    {
        token.ThrowIfCancellationRequested();
        if (_cache.TryGetValue(key, out T? value)) return value;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        // This starts before coalescing, so the cache wait and the fetch share one deadline.
        deadline.CancelAfter(_requestTimeout);
        var gate = RentGate(key);
        var entered = false;
        try
        {
            await gate.Semaphore.WaitAsync(deadline.Token);
            entered = true;
            if (_cache.TryGetValue(key, out value)) return value;
            value = await factory(deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            if (value is not null && (shouldCache?.Invoke(value) ?? true))
                _cache.Set(key, value, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = cacheDuration?.Invoke(value) ?? duration,
                    Size = Math.Max(1, size(value))
                });
            return value;
        }
        finally
        {
            if (entered) gate.Semaphore.Release();
            ReturnGate(key, gate);
        }
    }

    private KeyGate RentGate(string key)
    {
        lock (_poolLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_gates.TryGetValue(key, out var gate))
            {
                if (_gates.Count >= MaximumActiveKeys)
                    throw new WeatherRequestLimitException("Weather loading is busy. Please try again shortly.");
                gate = new KeyGate();
                _gates.Add(key, gate);
            }
            gate.Users++;
            return gate;
        }
    }

    private void ReturnGate(string key, KeyGate gate)
    {
        lock (_poolLock)
        {
            if (--gate.Users != 0) return;
            _gates.Remove(key);
            gate.Semaphore.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_poolLock)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _cache.Dispose();
        // Gates with active callers are disposed by the last caller in ReturnGate.
    }
}
