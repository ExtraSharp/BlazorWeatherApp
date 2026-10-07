using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Globalization;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Server.Tests;

internal sealed class WeatherTestEnvironment : IDisposable
{
    public BrightSkyOptions Settings { get; } = new() { EarliestYear = 2000 };
    public TestHandler Handler { get; } = new();
    public TestClock Clock { get; } = new(new DateTimeOffset(2026, 10, 7, 12, 0, 0, TimeSpan.Zero));
    public WeatherCache Cache { get; }
    public BrightSkyFetchGate Gate { get; }
    public HttpClient Client { get; }
    public WeatherClientRequestBudget ClientBudget { get; }
    public ApiService Api { get; }
    public WeatherService Weather { get; }
    public WeatherDashboardService Dashboard { get; }
    public WeatherTestEnvironment(Action<BrightSkyOptions>? configure = null)
    {
        configure?.Invoke(Settings);
        var options = Microsoft.Extensions.Options.Options.Create(Settings);
        Cache = new(options);
        Gate = new(options);
        ClientBudget = new(options);
        Client = new(Handler) { BaseAddress = new("https://api.brightsky.dev/") };
        Api = new(Client, Cache, Gate, options, NullLogger<ApiService>.Instance, ClientBudget);
        Weather = new(Api, Clock, Cache, options, NullLogger<WeatherService>.Instance);
        Dashboard = new(Api, Weather, Clock, NullLogger<WeatherDashboardService>.Instance);
    }
    public void Dispose() { Client.Dispose(); Cache.Dispose(); Gate.Dispose(); ClientBudget.Dispose(); }
    public sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
    public sealed class TestHandler : HttpMessageHandler
    {
        public ConcurrentBag<Uri> Requests { get; } = [];
        public Func<Uri, HttpResponseMessage>? Response { get; set; }
        public int DelayMilliseconds { get; set; }
        public Func<Uri, CancellationToken, Task>? BeforeResponse { get; set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri!;
            Requests.Add(uri);
            if (BeforeResponse is not null) await BeforeResponse(uri, token);
            if (DelayMilliseconds > 0) await Task.Delay(DelayMilliseconds, token);
            if (Response is not null) return Response(uri);
            var sources = new[] { new Source { Id = 1, StationId = "1", StationName = "DRESDEN", ObservationType = "synop", Latitude = 51.04, Longitude = 13.74 } };
            if (uri.AbsolutePath == "/sources") return Json(new MultipleWeatherResponseModel { Sources = sources });
            if (uri.AbsolutePath == "/current_weather") return Json(new WeatherResponseModel
            {
                Weather = new WeatherModel { SourceId = 1, TimeStamp = new(2026, 10, 7, 12, 0, 0, TimeSpan.Zero), Temperature = 18, Icon = "rain" }, Sources = sources
            });
            var query = QueryHelpers.ParseQuery(uri.Query);
            var start = DateTime.Parse(query["date"].ToString(), CultureInfo.InvariantCulture);
            var end = DateTime.Parse(query["last_date"].ToString(), CultureInfo.InvariantCulture);
            var observations = Enumerable.Range(0, (end - start).Days + 1).Select(day => new WeatherModel
            {
                SourceId = 1, TimeStamp = new DateTimeOffset(start.AddDays(day).AddHours(12), TimeSpan.Zero),
                Temperature = 20, Precipitation = 1, SunshineHours = 60
            }).ToArray();
            return Json(new MultipleWeatherResponseModel { Weather = observations, Sources = sources });
        }
        public static HttpResponseMessage Json<T>(T payload) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
    }
}
