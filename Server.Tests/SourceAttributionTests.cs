namespace Server.Tests;

public sealed class SourceAttributionTests
{
    [Fact]
    public async Task UndisplayedFallbackMeasures_DoNotAddStations()
    {
        using var env = new WeatherTestEnvironment();
        env.Handler.Response = _ => WeatherTestEnvironment.TestHandler.Json(new MultipleWeatherResponseModel
        {
            Weather = [new() { TimeStamp = new(2025, 10, 1, 12, 0, 0, TimeSpan.FromHours(2)), SourceId = 1,
                Temperature = 20, Precipitation = 2, SunshineHours = 60, FallbackSourceIds = new()
                { ["wind_speed"] = 2, ["visibility"] = 2, ["pressure_msl"] = 2, ["solar"] = 2, ["precipitation"] = 3, ["sunshine"] = 4 } }],
            Sources = [new() { Id = 1, StationName = "TEMPERATURE" }, new() { Id = 2, StationName = "WIND" },
                new() { Id = 3, StationName = "RAIN" }, new() { Id = 4, StationName = "SUNSHINE" }]
        });
        var series = await env.Api.GetDailyWeatherData(new(2025, 10, 1), new(2025, 10, 2), "51", "13");
        Assert.Equal(new[] { "Rain", "Sunshine", "Temperature" }, series!.Sources);
    }

    [Fact]
    public async Task AnniversaryComparison_ReportsOnlySourcesForThatDate()
    {
        using var env = new WeatherTestEnvironment(options => options.HistoricalYears = 1);
        env.Clock.Now = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);
        env.Handler.Response = _ => WeatherTestEnvironment.TestHandler.Json(new MultipleWeatherResponseModel
        {
            Weather = [new() { TimeStamp = new(2025, 10, 1, 12, 0, 0, TimeSpan.FromHours(2)), SourceId = 1, Temperature = 20 },
                new() { TimeStamp = new(2025, 10, 2, 12, 0, 0, TimeSpan.FromHours(2)), SourceId = 2, Temperature = 21 }],
            Sources = [new() { Id = 1, StationName = "FIRST DAY" }, new() { Id = 2, StationName = "SECOND DAY" }]
        });
        var series = await env.Weather.GetWeatherDataForDisplay("51", "13");
        Assert.Single(series.Items);
        Assert.Equal(new[] { "First Day" }, series.Sources);
    }
}
