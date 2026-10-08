using System.Text;
using System.Text.Json.Nodes;

namespace Server.Tests;

public sealed class SummerSunshineCoverageTests
{
    // Unmodified Bright Sky response captured 8 October 2026, from DWD open observations:
    // https://api.brightsky.dev/weather?lat=55.0167&lon=8.4333&date=2015-06-01&last_date=2015-07-01&tz=Europe%2FBerlin
    private static string Fixture => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "list-2015-06.json"));

    private static async Task<DailyWeatherSummary> ReadDay(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return Assert.Single((await WeatherRangeReader.ReadAsync(stream, new(2015, 6, 21), new(2015, 6, 22))).Items);
    }

    [Fact]
    public async Task RealJuneArchive_NullWindowOverlappingDaylightRemainsIncomplete()
    {
        var day = await ReadDay(Fixture);
        Assert.Equal(24, day.ExpectedIntervals);
        Assert.Equal(18, day.SunshineObservations);
        Assert.Equal(5, day.SunshineNightIntervals);
        Assert.Equal(182d / 60, day.SunshineHours!.Value, 6);
        Assert.False(day.CompleteSunshine);
        Assert.True(day.CompletePrecipitation);
        Assert.NotNull(day.MeanTemp);
        // The missing 20:00–21:00 UTC interval begins while the sun is still above the horizon.
        Assert.True(SolarPosition.Altitude(new(2015, 6, 21, 20, 0, 0, TimeSpan.Zero), 55.011, 8.4125) > 0);
        var historical = WeatherDashboardService.CreateHistoricalAverages([day]);
        Assert.Null(historical!.SunshineHours);
        Assert.Equal(0, historical.CompleteSunshineDays);
        Assert.Equal(1, historical.CompletePrecipitationDays);
        Assert.NotNull(historical.MeanTemp);
    }

    [Fact]
    public async Task AMeasuredZeroInTheTwilightInterval_CompletesTheDay()
    {
        var data = JsonNode.Parse(Fixture)!;
        var twilight = data["weather"]!.AsArray().Single(row =>
            row!["timestamp"]!.GetValue<string>() == "2015-06-21T23:00:00+02:00");
        Assert.Null(twilight!["sunshine"]);
        twilight["sunshine"] = 0;
        var day = await ReadDay(data.ToJsonString());
        Assert.Equal(19, day.SunshineObservations);
        Assert.Equal(5, day.SunshineNightIntervals);
        Assert.True(day.CompleteSunshine);
        Assert.Equal(day.SunshineHours, WeatherDashboardService.CreateHistoricalAverages([day])!.SunshineHours);
    }

    [Fact]
    public async Task RealJuneMonth_PreservesRainAndTemperatureWithoutInventingSunshineTotals()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Fixture));
        var days = (await WeatherRangeReader.ReadAsync(stream, new(2015, 6, 1), new(2015, 7, 1))).Items;
        Assert.Equal(30, days.Count);
        Assert.All(days, day => Assert.False(day.CompleteSunshine));
        Assert.All(days, day => Assert.True(day.CompletePrecipitation));
        var month = Assert.Single(WeatherService.BuildClimateChartData(days, [2015]));
        Assert.Equal(0, month.CompleteSunshineYears);
        Assert.Null(month.SunshineHours);
        Assert.True(month.SunshineCoverage < 1);
        Assert.Equal(1, month.CompletePrecipitationYears);
        Assert.NotNull(month.MeanTemp);
    }
}
