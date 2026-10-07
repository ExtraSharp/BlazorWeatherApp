using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Server.Tests;

internal sealed class WeatherApplicationFactory(Dictionary<string, string?>? settings = null) : WebApplicationFactory<Program>
{
    public WeatherTestEnvironment.TestHandler Upstream { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings ?? []));
        builder.ConfigureTestServices(services => services.AddHttpClient<ApiService>()
            .ConfigurePrimaryHttpMessageHandler(() => Upstream));
    }

    public Task<Microsoft.AspNetCore.Http.HttpContext> SendAsync(string clientIp, string proxyIp = "127.0.0.1",
        string path = "/", bool https = false) => Server.SendAsync(context =>
    {
        context.Connection.RemoteIpAddress = IPAddress.Parse(proxyIp);
        context.Request.Host = new("weather.test");
        context.Request.Path = path;
        context.Request.Headers["X-Forwarded-For"] = clientIp;
        context.Request.Headers["X-Forwarded-Proto"] = https ? "https" : "http";
    });
}
