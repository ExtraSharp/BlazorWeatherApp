using System.Net;

namespace Server.Tests;

public sealed class ForwardedHeaderTrustTests
{
    [Fact]
    public async Task AutomaticForwarding_DoesNotTrustUnknownProxies()
    {
        await using var app = new WeatherApplicationFactory(automaticForwarding: true);
        var context = await app.SendAsync("198.51.100.1", "203.0.113.44", https: true);
        Assert.Equal(IPAddress.Parse("203.0.113.44"), context.Connection.RemoteIpAddress);
        Assert.False(context.Request.IsHttps);
        Assert.Contains("connect-src 'self' ws://weather.test;", context.Response.Headers.ContentSecurityPolicy.ToString());
    }

    [Fact]
    public async Task ExplicitTrustedNetwork_StillWorksWithAutomaticForwarding()
    {
        await using var app = new WeatherApplicationFactory(new() { ["ReverseProxy:KnownNetworks:0"] = "203.0.113.0/24" }, automaticForwarding: true);
        var context = await app.SendAsync("198.51.100.1", "203.0.113.44", https: true);
        Assert.Equal(IPAddress.Parse("198.51.100.1"), context.Connection.RemoteIpAddress);
        Assert.True(context.Request.IsHttps);
        Assert.Contains("connect-src 'self' wss://weather.test;", context.Response.Headers.ContentSecurityPolicy.ToString());
    }
}
