using System.Text;
using System.Text.Json.Nodes;

namespace Server.Tests;

public sealed class ArchiveSunshineTests
{
    // Unmodified Bright Sky response captured 8 October 2026 (DWD open observations):
    // https://api.brightsky.dev/weather?lat=51.04&lon=13.74&date=2023-10-01&last_date=2023-10-02&tz=Europe%2FBerlin
    private static string Fixture => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "dresden-2023-10-01.json"));
    private static async Task<DailyWeatherSummary> ReadDay(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return Assert.Single((await WeatherRangeReader.ReadAsync(stream, new(2023, 10, 1), new(2023, 10, 2))).Items);
    }

    [Fact]
    public async Task RealNightNulls_DoNotDiscardAnOtherwiseCompleteSunshineDay()
    {
        var day = await ReadDay(Fixture);
        Assert.True(day.CompletePrecipitation);
        Assert.True(day.CompleteSunshine);
        Assert.Equal(6, day.SunshineNightIntervals);
        Assert.Equal(18, day.SunshineObservations);
        Assert.Equal(155d / 60, day.SunshineHours!.Value, 6);
        var historical = WeatherDashboardService.CreateHistoricalAverages([day]);
        Assert.Equal(day.SunshineHours, historical!.SunshineHours);
    }

    [Fact]
    public async Task MissingDaylightValue_RemainsIncomplete()
    {
        var data = JsonNode.Parse(Fixture)!;
        var noon = data["weather"]!.AsArray().Single(row => row!["timestamp"]!.GetValue<string>().Contains("T12:00:00"));
        noon!["sunshine"] = null;
        var day = await ReadDay(data.ToJsonString());
        Assert.False(day.CompleteSunshine);
        Assert.True(day.CompletePrecipitation);
        Assert.Null(WeatherDashboardService.CreateHistoricalAverages([day])!.SunshineHours);
    }

    [Fact]
    public async Task AnAbsentNightRow_IsNotInferred()
    {
        var data = JsonNode.Parse(Fixture)!;
        var weather = data["weather"]!.AsArray();
        weather.Remove(weather.Single(row => row!["timestamp"]!.GetValue<string>().Contains("T01:00:00")));
        var day = await ReadDay(data.ToJsonString());
        Assert.False(day.CompleteSunshine);
        Assert.False(day.CompletePrecipitation);
    }

    [Fact]
    public async Task UnknownSourceCoordinates_LeaveNullSunshineUnknown()
    {
        var data = JsonNode.Parse(Fixture)!;
        foreach (var source in data["sources"]!.AsArray())
        { source!.AsObject().Remove("lat"); source.AsObject().Remove("lon"); }
        Assert.False((await ReadDay(data.ToJsonString())).CompleteSunshine);
    }

    [Fact]
    public async Task RealNightPattern_WithClockChange_ProducesACompleteMonthlyTotal()
    {
        var template = System.Text.Json.JsonSerializer.Deserialize<MultipleWeatherResponseModel>(Fixture)!;
        var hours = template.Weather.OfType<WeatherModel>().GroupBy(row => WeatherTime.LocalDate(row.TimeStamp).Day == 1
            ? TimeZoneInfo.ConvertTime(row.TimeStamp, WeatherTime.Zone).Hour : 0).ToDictionary(group => group.Key, group => group.First());
        var start = new DateTime(2023, 10, 1);
        var end = start.AddMonths(1);
        var utc = TimeZoneInfo.ConvertTimeToUtc(start, WeatherTime.Zone);
        var count = (int)(TimeZoneInfo.ConvertTimeToUtc(end, WeatherTime.Zone) - utc).TotalHours;
        var payload = new MultipleWeatherResponseModel
        {
            Sources = template.Sources,
            Weather = Enumerable.Range(0, count + 1).Select(offset =>
            {
                var timestamp = new DateTimeOffset(utc.AddHours(offset));
                var row = hours[TimeZoneInfo.ConvertTime(timestamp, WeatherTime.Zone).Hour];
                return new WeatherModel { TimeStamp = timestamp, SourceId = row.SourceId, FallbackSourceIds = row.FallbackSourceIds,
                    Temperature = row.Temperature, Precipitation = row.Precipitation, SunshineHours = row.SunshineHours };
            }).ToArray()
        };
        using var stream = new MemoryStream(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(payload));
        var days = (await WeatherRangeReader.ReadAsync(stream, start, end)).Items;
        Assert.Equal(31, days.Count);
        Assert.All(days, day => Assert.True(day.CompleteSunshine));
        Assert.Equal(25, days.Single(day => day.Date.Day == 29).ExpectedIntervals);
        var month = Assert.Single(WeatherService.BuildClimateChartData(days, [2023]));
        Assert.Equal(1, month.CompleteSunshineYears);
        Assert.Equal(1, month.SunshineCoverage);
        Assert.False(month.IsIncomplete);
        Assert.Equal(31 * 155d / 60, month.SunshineHours!.Value, 6);
    }

    [Fact]
    public async Task SunshineFallbackCoordinates_DetermineWhetherAnIntervalIsNight()
    {
        var data = JsonNode.Parse(Fixture)!;
        var row = data["weather"]!.AsArray().Single(item => item!["timestamp"]!.GetValue<string>().Contains("T02:00:00"));
        row!["fallback_source_ids"]!["sunshine"] = 999;
        data["sources"]!.AsArray().Add(new JsonObject { ["id"] = 999, ["lat"] = 0, ["lon"] = 180, ["station_name"] = "OTHER HEMISPHERE" });
        Assert.False((await ReadDay(data.ToJsonString())).CompleteSunshine);
    }
}
