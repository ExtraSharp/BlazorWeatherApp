using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Polly.CircuitBreaker;

namespace Server.Tests;

public sealed class CircuitBreakerTests
{
    [Fact]
    public async Task LocalBudgetRejections_DoNotDiluteActualUpstreamFailures()
    {
        await using var app = new WeatherApplicationFactory(new() { ["BrightSky:ClientRequestsPerMinute"] = "1" });
        using var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(ApiService));
        using var circuit = app.Services.CreateScope();
        var budget = circuit.ServiceProvider.GetRequiredService<WeatherClientRequestBudget>();
        app.Upstream.Response = _ => new(HttpStatusCode.OK);
        async Task<HttpResponseMessage> LocalAttempt()
        {
            // POST disables retries, allowing the breaker sample to be tested without real delays.
            using var request = new HttpRequestMessage(HttpMethod.Post, "weather");
            request.Options.Set(WeatherClientRequestBudget.RequestKey, budget);
            return await client.SendAsync(request);
        }
        using (await LocalAttempt()) { }
        for (var attempt = 0; attempt < 20; attempt++)
            await Assert.ThrowsAsync<WeatherRequestLimitException>(LocalAttempt);
        Assert.Single(app.Upstream.Requests);
        app.Upstream.Response = _ => new(HttpStatusCode.InternalServerError);
        for (var attempt = 0; attempt < 7; attempt++)
        {
            using var response = await client.PostAsync("weather", null);
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        }
        await Assert.ThrowsAsync<BrokenCircuitException>(() => client.PostAsync("weather", null));
        Assert.Equal(8, app.Upstream.Requests.Count);
    }

    [Fact]
    public async Task ValidNoDataResponses_DoNotOpenTheCircuit()
    {
        await using var app = new WeatherApplicationFactory();
        using var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(ApiService));
        app.Upstream.Response = _ => new(HttpStatusCode.NotFound);
        for (var attempt = 0; attempt < 12; attempt++)
        { using var response = await client.PostAsync("weather", null); Assert.Equal(HttpStatusCode.NotFound, response.StatusCode); }
        app.Upstream.Response = _ => new(HttpStatusCode.OK);
        using var recovered = await client.PostAsync("weather", null);
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
    }
}
