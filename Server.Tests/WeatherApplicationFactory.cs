using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Server.Tests;

internal sealed class WeatherApplicationFactory(Dictionary<string, string?>? settings = null, bool stubUpstream = true,
    bool automaticForwarding = false) : WebApplicationFactory<Program>
{
    public WeatherTestEnvironment.TestHandler Upstream { get; } = new();
    public TestLogProvider Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        if (automaticForwarding) builder.UseSetting("ForwardedHeaders_Enabled", "true");
        builder.UseStaticWebAssets();
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings ?? []));
        builder.ConfigureTestServices(services =>
        {
            if (stubUpstream) services.AddHttpClient<ApiService>().ConfigurePrimaryHttpMessageHandler(() => Upstream);
            services.AddLogging(logging => logging.AddProvider(Logs));
        });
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

internal sealed class TestLogProvider : Microsoft.Extensions.Logging.ILoggerProvider
{
    public System.Collections.Concurrent.ConcurrentBag<string> Messages { get; } = [];
    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => new CaptureLogger(Messages);
    public void Dispose() { }
    private sealed class CaptureLogger(System.Collections.Concurrent.ConcurrentBag<string> messages) : Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel level) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel level, Microsoft.Extensions.Logging.EventId id,
            TState state, Exception? exception, Func<TState, Exception?, string> formatter) => messages.Add(formatter(state, exception));
    }
}
