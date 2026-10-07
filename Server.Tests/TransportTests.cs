using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace Server.Tests;

public sealed class TransportTests
{
    [Theory]
    [InlineData(false, "ws://weather.test")]
    [InlineData(true, "wss://weather.test")]
    public async Task Csp_RestrictsWebSocketsToTheApplicationOrigin(bool https, string origin)
    {
        await using var app = new WeatherApplicationFactory();
        var response = await app.SendAsync("198.51.100.1", https: https);
        var policy = response.Response.Headers.ContentSecurityPolicy.ToString();
        Assert.Contains($"connect-src 'self' {origin};", policy);
        Assert.DoesNotContain("ws: wss:", policy);
    }

    [Fact]
    public async Task HttpClient_EnablesCompressedResponses()
    {
        await using var app = new WeatherApplicationFactory(stubUpstream: false);
        using var scope = app.Services.CreateScope();
        var builder = scope.ServiceProvider.GetRequiredService<HttpMessageHandlerBuilder>();
        builder.Name = nameof(ApiService);
        var options = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(nameof(ApiService));
        foreach (var configure in options.HttpMessageHandlerBuilderActions) configure(builder);
        using var handler = builder.PrimaryHandler;
        Assert.Equal(DecompressionMethods.All, Assert.IsType<HttpClientHandler>(handler).AutomaticDecompression);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task OutboundLogs_DoNotRetainCoordinates(HttpStatusCode status)
    {
        await using var app = new WeatherApplicationFactory();
        app.Upstream.Response = _ => new(status);
        using var scope = app.Services.CreateScope();
        var api = scope.ServiceProvider.GetRequiredService<ApiService>();
        try { await api.GetCurrentWeatherData("52.37", "13.42"); } catch (HttpRequestException) { }
        Assert.NotEmpty(app.Logs.Messages);
        Assert.DoesNotContain(app.Logs.Messages, message => message.Contains("52.37") || message.Contains("13.42"));
    }
}
