using System.Net;
using Microsoft.Extensions.DependencyInjection;

namespace Server.Tests;

public sealed class RequestIsolationTests
{
    [Fact]
    public async Task IncomingLimit_DoesNotLockOutAnotherClientBehindTrustedProxy()
    {
        await using var app = new WeatherApplicationFactory();
        for (var i = 0; i < 60; i++) Assert.Equal(200, (await app.SendAsync("198.51.100.1")).Response.StatusCode);
        Assert.Equal(429, (await app.SendAsync("198.51.100.1")).Response.StatusCode);
        Assert.Equal(200, (await app.SendAsync("198.51.100.2")).Response.StatusCode);
        Assert.Equal(200, (await app.SendAsync("198.51.100.1", path: "/health")).Response.StatusCode);
    }

    [Fact]
    public async Task UnknownProxy_CannotBypassLimitBySpoofingForwardedAddresses()
    {
        await using var app = new WeatherApplicationFactory();
        for (var i = 1; i <= 60; i++)
            Assert.Equal(200, (await app.SendAsync($"198.51.100.{i}", "203.0.113.10")).Response.StatusCode);
        Assert.Equal(429, (await app.SendAsync("198.51.100.61", "203.0.113.10")).Response.StatusCode);
    }

    [Fact]
    public async Task EmptyDashboardResults_AreSharedAndBrieflyCached()
    {
        using var env = new WeatherTestEnvironment(options => options.EarliestYear = 2010);
        env.Handler.DelayMilliseconds = 2;
        env.Handler.Response = _ => new(HttpStatusCode.NotFound);
        for (var i = 0; i < 3; i++) await env.Dashboard.GetDashboardAsync("0", "0", new(2026, 10, 1));
        Assert.Equal(22, env.Handler.Requests.Count);
    }

    [Fact]
    public async Task CachedMonthNavigation_DoesNotSpendUpstreamBudget()
    {
        using var env = new WeatherTestEnvironment(options => options.EarliestYear = 2010);
        await env.Dashboard.GetDashboardAsync("51.04", "13.74", new(2026, 10, 1));
        for (var i = 0; i < 12; i++) await env.Dashboard.GetMonthlyChartAsync("51.04", "13.74", new(2026, 10, 1));
        Assert.Equal(22, env.Handler.Requests.Count);
    }

    [Fact]
    public async Task CircuitBudget_ChargesRequestsAndLeavesOtherCircuitsCapacity()
    {
        await using var app = new WeatherApplicationFactory(new() { ["BrightSky:ClientRequestsPerMinute"] = "2" });
        using var firstCircuit = app.Services.CreateScope();
        var firstApi = firstCircuit.ServiceProvider.GetRequiredService<ApiService>();
        await firstApi.GetCurrentWeatherData("50", "13");
        await firstApi.GetCurrentWeatherData("51", "13");
        await Assert.ThrowsAsync<WeatherRequestLimitException>(() => firstApi.GetCurrentWeatherData("52", "13"));
        using var secondCircuit = app.Services.CreateScope();
        var secondApi = secondCircuit.ServiceProvider.GetRequiredService<ApiService>();
        Assert.NotNull((await secondApi.GetCurrentWeatherData("52", "13"))?.Weather);
        Assert.Equal(3, app.Upstream.Requests.Count);
    }

    [Fact]
    public async Task ResilienceRetries_ConsumeTheOriginatingCircuitsBudget()
    {
        await using var app = new WeatherApplicationFactory(new() { ["BrightSky:ClientRequestsPerMinute"] = "2" });
        app.Upstream.Response = _ => new(HttpStatusCode.ServiceUnavailable);
        using var circuit = app.Services.CreateScope();
        var api = circuit.ServiceProvider.GetRequiredService<ApiService>();
        await Assert.ThrowsAsync<WeatherRequestLimitException>(() => api.GetCurrentWeatherData("50", "13"));
        Assert.Equal(2, app.Upstream.Requests.Count);
    }

    [Fact]
    public async Task ProductionArchiveBoundary_UsesSixteenSharedMonths()
    {
        using var env = new WeatherTestEnvironment(options => options.EarliestYear = 2010);
        var snapshot = await env.Dashboard.GetDashboardAsync("51.04", "13.74", new(2026, 10, 1));
        Assert.Equal(16, snapshot.HistoricalAverages!.SampleCount);
        Assert.Equal(22, env.Handler.Requests.Count);
        Assert.StartsWith("2010–2025", snapshot.ChartPeriod);
    }

    [Fact]
    public async Task NoDataCache_ExpiresBeforeTheHistoricalLifetime()
    {
        using var env = new WeatherTestEnvironment(options => options.NegativeCacheSeconds = 1);
        env.Handler.Response = _ => new(HttpStatusCode.NotFound);
        Assert.Null((await env.Api.GetCurrentWeatherData("0", "0"))?.Weather);
        Assert.Null((await env.Api.GetCurrentWeatherData("0", "0"))?.Weather);
        Assert.Single(env.Handler.Requests);
        await Task.Delay(1100);
        env.Handler.Response = null;
        Assert.NotNull((await env.Api.GetCurrentWeatherData("0", "0"))?.Weather);
        Assert.Equal(2, env.Handler.Requests.Count);
    }

    [Theory]
    [InlineData("BrightSky:ClientRequestsPerMinute", "0")]
    [InlineData("BrightSky:ClientRequestsPerMinute", "120")]
    [InlineData("BrightSky:NegativeCacheSeconds", "0")]
    [InlineData("ReverseProxy:KnownNetworks:0", "0.0.0.0/0")]
    [InlineData("ReverseProxy:KnownProxies:0", "not-an-address")]
    public async Task Startup_RejectsInvalidBudgetsAndUnrestrictedProxyTrust(string key, string value)
    {
        await using var app = new WeatherApplicationFactory(new() { [key] = value });
        Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(() => app.CreateClient());
    }
}
