namespace Server.Tests;

public sealed class StationCacheTests
{
    [Fact]
    public async Task Cache_RetainsOnlyTheSmallStationPickerProjection()
    {
        using var env = new WeatherTestEnvironment(options => options.CacheSizeLimit = 4);
        env.Handler.Response = _ => WeatherTestEnvironment.TestHandler.Json(new MultipleWeatherResponseModel
        {
            Sources = Enumerable.Range(0, 12).Select(id => new Source
            {
                Id = id, StationId = "one-station", StationName = "DRESDEN", Latitude = 51, Longitude = 13,
                ObservationType = id < 2 ? "synop" : "historical"
            }).ToArray()
        });
        Assert.Single(await env.Dashboard.GetStationOptionsAsync());
        Assert.Single(await env.Dashboard.GetStationOptionsAsync());
        Assert.Single(env.Handler.Requests);
    }

    [Fact]
    public async Task StationNames_UseLinguisticOrderForUmlauts()
    {
        using var env = new WeatherTestEnvironment();
        env.Handler.Response = _ => WeatherTestEnvironment.TestHandler.Json(new MultipleWeatherResponseModel
        {
            Sources = new[] { "ZEITZ", "ÖHRINGEN", "ÄLTESTADT", "BERLIN" }.Select((name, id) => new Source
            { Id = id, StationId = id.ToString(), StationName = name, ObservationType = "synop", Latitude = 51, Longitude = 13 }).ToArray()
        });
        var stations = await env.Dashboard.GetStationOptionsAsync();
        Assert.Equal(new[] { "Ältestadt", "Berlin", "Öhringen", "Zeitz" }, stations.Select(station => station.Text));
    }
}
