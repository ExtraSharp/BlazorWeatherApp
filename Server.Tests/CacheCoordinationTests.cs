using Microsoft.Extensions.Options;

namespace Server.Tests;

public sealed class CacheCoordinationTests
{
    [Fact]
    public async Task UnrelatedKeys_DoNotWaitForTheSameOldStripe()
    {
        using var cache = new WeatherCache(Microsoft.Extensions.Options.Options.Create(new BrightSkyOptions()));
        const string slowKey = "slow-location";
        var stripe = (uint)StringComparer.Ordinal.GetHashCode(slowKey) % 64;
        var fastKey = Enumerable.Range(0, 100000).Select(index => $"other-location-{index}")
            .First(key => (uint)StringComparer.Ordinal.GetHashCode(key) % 64 == stripe);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = cache.GetOrCreateAsync(slowKey, TimeSpan.FromHours(1), async token =>
        { entered.SetResult(); await release.Task.WaitAsync(token); return "slow"; }, _ => 1, default);
        await entered.Task;
        var fast = cache.GetOrCreateAsync(fastKey, TimeSpan.FromHours(1), _ => Task.FromResult<string?>("fast"), _ => 1, default);
        try { Assert.Equal("fast", await fast.WaitAsync(TimeSpan.FromSeconds(1))); }
        finally { release.TrySetResult(); await slow; await fast; }
    }

    [Fact]
    public async Task CacheMissDeadline_StartsBeforeFactoryWork()
    {
        using var cache = new WeatherCache(Microsoft.Extensions.Options.Options.Create(new BrightSkyOptions { RequestTimeoutSeconds = 1 }));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loading = cache.GetOrCreateAsync("slow", TimeSpan.FromHours(1), async token =>
        { await release.Task.WaitAsync(token); return "value"; }, _ => 1, default);
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loading.WaitAsync(TimeSpan.FromSeconds(2)));
        }
        finally
        {
            release.TrySetResult();
            try { await loading; } catch (OperationCanceledException) { }
        }
        Assert.Equal("fresh", await cache.GetOrCreateAsync("slow", TimeSpan.FromHours(1),
            _ => Task.FromResult<string?>("fresh"), _ => 1, default));
    }
}
