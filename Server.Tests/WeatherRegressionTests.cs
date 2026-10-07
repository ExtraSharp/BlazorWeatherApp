using System.Net;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Server.Components.Pages;

namespace Server.Tests;

public sealed class WeatherRegressionTests
{
    [Theory]
    [InlineData("rain", "rainy")]
    [InlineData("fog", "fog")]
    [InlineData("wind", "wind")]
    [InlineData("sleet", "sleet")]
    [InlineData("snow", "snow")]
    [InlineData("hail", "hail")]
    [InlineData("clear-day", "sunny")]
    [InlineData("partly-cloudy-night", "cloudy-night")]
    [InlineData("unrecognised", "unknown")]
    [InlineData(null, "unknown")]
    public void Icons_MapConditionsToAssets(string? input, string expected) => Assert.Equal(expected, WeatherDashboardService.MapIcon(input));

    [Fact]
    public void DailyMeans_IgnoreNullTemperatureWithoutLosingOtherMeasurements()
    {
        WeatherModel Reading(int hour, double? temperature, double? rain, double? sunshine) => new()
        { TimeStamp = new(2024, 7, 1, hour, 0, 0, TimeSpan.FromHours(2)), Temperature = temperature, Precipitation = rain, SunshineHours = sunshine };
        var day = Assert.Single(WeatherService.CreateDayModels([Reading(6, 20, 1, 60), Reading(12, null, 3, 30), Reading(18, 30, 2, 90)]));
        Assert.Equal(20, day.MinTemp); Assert.Equal(30, day.MaxTemp); Assert.Equal(25, day.MeanTemp);
        Assert.Equal(6, day.Precipitation); Assert.Equal(3, day.SunshineHours);
        Assert.Empty(WeatherService.CreateDayModels([Reading(6, null, 1, 60)]));
        var missing = Assert.Single(WeatherService.CreateDayModels([Reading(6, 20, null, null)]));
        Assert.Null(missing.Precipitation); Assert.Null(missing.SunshineHours);
    }

    [Fact]
    public void BerlinDate_UsesOffsetsAndDaylightSavingEvenOnUtcHost()
    {
        Assert.Equal(new DateTime(2026, 7, 2), WeatherTime.LocalDate(new(2026, 7, 1, 22, 30, 0, TimeSpan.Zero)));
        Assert.Equal(new DateTime(2026, 1, 2), WeatherTime.LocalDate(new(2026, 1, 1, 23, 30, 0, TimeSpan.Zero)));
        using var env = new WeatherTestEnvironment();
        env.Clock.Now = new(2026, 7, 1, 22, 30, 0, TimeSpan.Zero);
        Assert.Equal(new DateTime(2026, 7, 2), env.Weather.Today);
        Assert.Equal("02 Jul 2026, 00:30 (Berlin)", WeatherTime.FormatUpdated(env.Clock.Now));
    }

    [Fact]
    public void AutumnClockChange_KeepsBothRepeatedHoursInOneDay()
    {
        var day = Assert.Single(WeatherService.CreateDayModels([
            new WeatherModel { TimeStamp = new(2026, 10, 25, 2, 0, 0, TimeSpan.FromHours(2)), Temperature = 10 },
            new WeatherModel { TimeStamp = new(2026, 10, 25, 2, 0, 0, TimeSpan.FromHours(1)), Temperature = 20 }
        ]));
        Assert.Equal(15, day.MeanTemp);
    }

    [Fact]
    public void MidnightAccumulation_BelongsToPreviousDayAndDoesNotAddFutureTemperature()
    {
        var day = Assert.Single(WeatherService.CreateDayModels([
            new WeatherModel { TimeStamp = new(2025, 7, 1, 0, 0, 0, TimeSpan.FromHours(2)), Temperature = 20, Precipitation = 100 },
            new WeatherModel { TimeStamp = new(2025, 7, 1, 12, 0, 0, TimeSpan.FromHours(2)), Temperature = 30, Precipitation = 2, SunshineHours = 60 },
            new WeatherModel { TimeStamp = new(2025, 7, 2, 0, 0, 0, TimeSpan.FromHours(2)), Temperature = -10, Precipitation = 3, SunshineHours = 30 }
        ], new(2025, 7, 1), new(2025, 7, 2)));
        Assert.Equal(20, day.MinTemp); Assert.Equal(25, day.MeanTemp);
        Assert.Equal(5, day.Precipitation); Assert.Equal(1.5, day.SunshineHours);
    }

    [Fact]
    public async Task HistoricalComparison_ExcludesTodayAndIncludesTwentyPreviousYears()
    {
        using var env = new WeatherTestEnvironment();
        var data = await env.Weather.GetWeatherDataForDisplay("51.04", "13.74");
        Assert.Equal(20, data.Items.Count);
        Assert.All(data.Items, day => { Assert.True(day.Date.Year < 2026); Assert.Equal(7, day.Date.Day); });
        Assert.All(env.Handler.Requests, request => Assert.Equal("Europe/Berlin", QueryHelpers.ParseQuery(request.Query)["tz"]));
    }

    [Fact]
    public async Task LeapDay_IncludesNonLeapYearsUsingFebruary28()
    {
        using var env = new WeatherTestEnvironment();
        env.Clock.Now = new(2028, 2, 29, 12, 0, 0, TimeSpan.Zero);
        var data = await env.Weather.GetWeatherDataForDisplay("51.04", "13.74");
        Assert.Equal(20, data.Items.Count);
        Assert.Contains(data.Items, day => day.Date == new DateTime(2027, 2, 28));
        Assert.Contains(data.Items, day => day.Date == new DateTime(2024, 2, 29));
    }

    [Fact]
    public async Task MonthlyComparison_UsesCompletedMonthsAndExcludesEndBoundary()
    {
        using var env = new WeatherTestEnvironment();
        var data = await env.Weather.GetChartDataForDisplay("51.04", "13.74", new DateTime(2026, 10, 1));
        Assert.All(data.Items, day => { Assert.Equal(10, day.Date.Month); Assert.True(day.Date.Year < 2026); });
        Assert.Equal(20 * 31, data.Items.Count);
        var past = await env.Weather.GetChartDataForDisplay("51.04", "13.74", new DateTime(2026, 9, 1));
        Assert.Contains(past.Items, day => day.Date.Year == 2026);
    }

    [Fact]
    public async Task ClimateSummary_UsesFiveCompleteYears()
    {
        using var env = new WeatherTestEnvironment();
        var data = await env.Weather.GetClimateChartData("51.04", "13.74");
        Assert.Equal(12, data.Items.Count);
        Assert.All(data.Items, month => Assert.Equal(5, month.SampleCount));
        Assert.Equal(5, env.Handler.Requests.Count);
        Assert.DoesNotContain(env.Handler.Requests, request => QueryHelpers.ParseQuery(request.Query)["date"].ToString().StartsWith("2026", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProcessedMonthCache_ReusesResultsForHistoricalDayAndChart()
    {
        using var env = new WeatherTestEnvironment();
        await Task.WhenAll(env.Weather.GetWeatherDataForDisplay("51.04", "13.74"), env.Weather.GetChartDataForDisplay("51.04", "13.74"));
        Assert.Equal(20, env.Handler.Requests.Count);
        await env.Weather.GetChartDataForDisplay("51.04", "13.74");
        Assert.Equal(20, env.Handler.Requests.Count);
    }

    [Fact]
    public void MissingMonths_StayNullAndCannotCreateZeroRecord()
    {
        var months = WeatherService.BuildClimateChartData([new(new(2025, 7, 1), 30, 20, 25, 2, 1)]);
        var matrix = WeatherDashboardService.CreateHeatMapData(months);
        Assert.Null(matrix[0, 0]); Assert.Equal(20, matrix[6, 0]); Assert.Equal(20, matrix[12, 0]);
        Assert.Null(matrix[12, 5]); Assert.Null(matrix[12, 1]);
        Assert.Null(WeatherDashboardService.CreateHistoricalAverages([]));
    }

    [Fact]
    public void DailyChart_OrdersNumericDaysAndAveragesPrecipitation()
    {
        var days = WeatherService.GroupDayModels([
            new(new(2024, 1, 10), 10, 2, 6, 12, 1), new(new(2025, 1, 10), 14, 4, 8, 18, 1),
            new(new(2024, 1, 2), 20, 10, 15, null, null)
        ]);
        Assert.Equal("2", days[0].X); Assert.Equal("10", days[1].X); Assert.Equal(15, days[1].Precipitation);
    }

    [Fact]
    public async Task FailedCurrentRequest_PreservesOtherSections()
    {
        using var env = new WeatherTestEnvironment();
        env.Handler.Response = uri => uri.AbsolutePath == "/current_weather" ? new(HttpStatusCode.ServiceUnavailable)
            : WeatherTestEnvironment.TestHandler.Json(new MultipleWeatherResponseModel
            { Weather = [new WeatherModel { TimeStamp = new(2025, 10, 7, 12, 0, 0, TimeSpan.Zero), Temperature = 20 }] });
        var snapshot = await env.Dashboard.GetDashboardAsync("51.04", "13.74", new(2026, 10, 1));
        Assert.Null(snapshot.CurrentWeather); Assert.NotNull(snapshot.CurrentError);
        Assert.NotNull(snapshot.HistoricalAverages); Assert.NotEmpty(snapshot.Temperatures); Assert.NotNull(snapshot.HeatMapData);
    }

    [Fact]
    public async Task FailedHistoricalRequests_PreserveCurrentConditions()
    {
        using var env = new WeatherTestEnvironment();
        env.Handler.Response = uri => uri.AbsolutePath == "/current_weather"
            ? WeatherTestEnvironment.TestHandler.Json(new WeatherResponseModel { Weather = new() { Temperature = 20, Icon = "rain" } })
            : new(HttpStatusCode.ServiceUnavailable);
        var snapshot = await env.Dashboard.GetDashboardAsync("51.04", "13.74", new(2026, 10, 1));
        Assert.NotNull(snapshot.CurrentWeather); Assert.NotNull(snapshot.HistoricalError);
        Assert.NotNull(snapshot.ChartError); Assert.NotNull(snapshot.ClimateError); Assert.Null(snapshot.HistoricalAverages);
    }

    [Fact]
    public async Task FutureMonth_IsRejectedBeforeUpstreamCall()
    {
        using var env = new WeatherTestEnvironment();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => env.Dashboard.GetMonthlyChartAsync("51.04", "13.74", new(2026, 11, 1)));
        Assert.Empty(env.Handler.Requests);
    }

    [Fact]
    public void InvalidCoordinates_PreserveLoadedDataAndStationError()
    {
        var state = new WeatherDashboardPageState(); state.Initialize(new(2026, 10, 7));
        var snapshot = new WeatherDashboardSnapshot { StationName = "Dresden" };
        state.ApplySnapshot(snapshot, "51.04", "13.74");
        state.StationErrorMessage = WeatherDashboardPageState.StationsUnavailableMessage;
        state.Latitude = "invalid";
        Assert.False(state.TryNormalizeCoordinates(out _, out _));
        state.SetError(WeatherDashboardPageState.InvalidCoordinatesMessage);
        Assert.Same(snapshot, state.Snapshot); Assert.Equal("51.04", state.LoadedLatitude);
        state.PrepareForDashboardLoad();
        Assert.NotNull(state.StationErrorMessage); Assert.Same(snapshot, state.Snapshot);
    }

    [Fact]
    public void PendingCoordinates_DoNotChangeChartLocationOrKeepStationSelection()
    {
        var state = new WeatherDashboardPageState(); state.Initialize(new(2026, 10, 7));
        state.SetStationOptions([new() { Id = "dresden", Latitude = 51.04, Longitude = 13.74 }]);
        state.ApplySnapshot(new(), "51.04", "13.74");
        Assert.Equal("dresden", state.SelectedStationId);
        state.Latitude = "52.00";
        Assert.Null(state.SelectedStationId); Assert.Equal("51.04", state.LoadedLatitude);
        Assert.False(state.CanGoNext(new(2026, 10, 7)));
        state.SetSelectedMonth(new(2026, 9, 1)); Assert.True(state.CanGoNext(new(2026, 10, 7)));
    }

    [Fact]
    public async Task CurrentCache_NormalizesKeysAndCoalescesConcurrentMisses()
    {
        using var env = new WeatherTestEnvironment(); env.Handler.DelayMilliseconds = 30;
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => env.Api.GetCurrentWeatherData("51,0400", "13.740")));
        Assert.All(results, result => Assert.NotNull(result?.Weather));
        var request = Assert.Single(env.Handler.Requests);
        Assert.Equal("Europe/Berlin", QueryHelpers.ParseQuery(request.Query)["tz"]);
        Assert.Equal("51.04", QueryHelpers.ParseQuery(request.Query)["lat"]);
    }

    [Theory]
    [InlineData("NaN", "13")]
    [InlineData("Infinity", "13")]
    [InlineData("91", "13")]
    [InlineData("51", "-181")]
    [InlineData("", "13")]
    public void Coordinates_RejectInvalidNumbers(string latitude, string longitude) =>
        Assert.Throws<ArgumentException>(() => ApiService.NormalizeCoordinates(latitude, longitude));

    [Fact]
    public async Task BoundedCache_DoesNotRetainOversizedResults()
    {
        using var cache = new WeatherCache(Microsoft.Extensions.Options.Options.Create(new BrightSkyOptions { CacheSizeLimit = 2 }));
        var calls = 0;
        Task<string?> Factory(CancellationToken _) { calls++; return Task.FromResult<string?>("large"); }
        await cache.GetOrCreateAsync("oversized", TimeSpan.FromDays(1), Factory, _ => 3, default);
        await cache.GetOrCreateAsync("oversized", TimeSpan.FromDays(1), Factory, _ => 3, default);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Cache_CancellationDoesNotLeaveKeyLocked()
    {
        using var env = new WeatherTestEnvironment(); env.Handler.DelayMilliseconds = 100;
        using var token = new CancellationTokenSource(10);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => env.Api.GetCurrentWeatherData("51.04", "13.74", token.Token));
        Assert.NotNull(await env.Api.GetCurrentWeatherData("51.04", "13.74"));
    }

    [Fact]
    public async Task UpstreamBudget_RejectsExcessRequests()
    {
        using var budget = new BrightSkyRequestBudget(Microsoft.Extensions.Options.Options.Create(new BrightSkyOptions { RequestsPerMinute = 1 }));
        using var handler = new BrightSkyRequestHandler(budget) { InnerHandler = new WeatherTestEnvironment.TestHandler() };
        using var client = new HttpClient(handler);
        using var first = await client.GetAsync("https://api.brightsky.dev/current_weather");
        await Assert.ThrowsAsync<WeatherRequestLimitException>(() => client.GetAsync("https://api.brightsky.dev/current_weather"));
    }

    [Fact]
    public async Task FetchGate_LimitsResponseBodyDeserializationAcrossLocations()
    {
        using var env = new WeatherTestEnvironment(settings => settings.MaxConcurrentRequests = 2);
        var active = 0;
        var maximum = 0;
        env.Handler.Response = _ => new(HttpStatusCode.OK)
        {
            Content = new SlowJsonContent(() =>
            {
                var count = Interlocked.Increment(ref active);
                int observed;
                do { observed = Volatile.Read(ref maximum); }
                while (count > observed && Interlocked.CompareExchange(ref maximum, count, observed) != observed);
            }, () => Interlocked.Decrement(ref active))
        };
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(index => env.Api.GetCurrentWeatherData((50 + index).ToString(), "13")));
        Assert.All(results, result => Assert.NotNull(result?.Weather));
        Assert.Equal(2, maximum);
    }

    [Fact]
    public async Task HistoricalSources_IncludeFallbackStations()
    {
        using var env = new WeatherTestEnvironment();
        env.Handler.Response = _ => WeatherTestEnvironment.TestHandler.Json(new MultipleWeatherResponseModel
        {
            Weather = [new WeatherModel { SourceId = 1, TimeStamp = new(2025, 10, 7, 12, 0, 0, TimeSpan.Zero), Temperature = 20,
                FallbackSourceIds = new() { ["precipitation"] = 2 } }],
            Sources = [new() { Id = 1, StationName = "DRESDEN" }, new() { Id = 2, StationName = "KLOTZSCHE" }]
        });
        var history = await env.Weather.GetWeatherDataForDisplay("51.04", "13.74");
        Assert.Equal(new[] { "Dresden", "Klotzsche" }, history.Sources);
    }

    [Fact]
    public async Task CircuitBudget_AppliesToSignalREvents()
    {
        using var env = new WeatherTestEnvironment(settings => settings.DashboardLoadsPerMinute = 1);
        await env.Dashboard.GetDashboardAsync("51.04", "13.74", new(2026, 10, 1));
        await Assert.ThrowsAsync<WeatherRequestLimitException>(() => env.Dashboard.GetMonthlyChartAsync("51.04", "13.74", new(2026, 9, 1)));
    }

    private sealed class SlowJsonContent(Action entered, Action exited) : HttpContent
    {
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            entered();
            try
            {
                await Task.Delay(30);
                await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes("{\"weather\":{\"temperature\":20},\"sources\":[]}"));
            }
            finally { exited(); }
        }
    }

    [Fact]
    public void NormalizeStationName_PreservesHyphenatedCasing() =>
        Assert.Equal("Frankfurt-Main West", WeatherDashboardService.NormalizeStationName("frankfurt-main west"));
}
