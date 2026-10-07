namespace Server;

// One size unit per summary/source; hourly historical payloads are never retained.
// Fixed lock stripes coalesce concurrent misses without an unbounded coordinate lock map.
public sealed class WeatherCache(IOptions<BrightSkyOptions> options) : IDisposable
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = options.Value.CacheSizeLimit });
    private readonly SemaphoreSlim[] _locks = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    public async Task<T?> GetOrCreateAsync<T>(string key, TimeSpan duration,
        Func<CancellationToken, Task<T?>> factory, Func<T, int> size, CancellationToken token,
        Func<T, bool>? shouldCache = null, Func<T, TimeSpan>? cacheDuration = null) where T : class
    {
        if (_cache.TryGetValue(key, out T? value)) return value;
        var gate = _locks[(uint)StringComparer.Ordinal.GetHashCode(key) % (uint)_locks.Length];
        await gate.WaitAsync(token);
        try
        {
            if (_cache.TryGetValue(key, out value)) return value;
            value = await factory(token);
            if (value is not null && (shouldCache?.Invoke(value) ?? true))
                _cache.Set(key, value, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = cacheDuration?.Invoke(value) ?? duration,
                    Size = Math.Max(1, size(value))
                });
            return value;
        }
        finally { gate.Release(); }
    }

    public void Dispose()
    {
        _cache.Dispose();
        foreach (var gate in _locks) gate.Dispose();
    }
}
