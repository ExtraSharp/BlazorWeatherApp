using System.Text;
using System.Text.Json;

namespace Server.Tests;

public sealed class WeatherRangeReaderTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(7, false)]
    [InlineData(4096, true)]
    public async Task FragmentedResponses_PreserveIndependentMeasuresBoundsAndFallbackSources(int chunkSize, bool sourcesFirst)
    {
        const string sources = "\"sources\":[{\"id\":1,\"station_name\":\"ÖHRINGEN\"},{\"id\":2,\"station_name\":\"BERLIN\"},{\"id\":3,\"station_name\":\"UNUSED\"}]";
        const string weather = """
            "weather":[null,
            {"timestamp":"2025-07-01T00:00:00+02:00","temperature":20,"precipitation":100,"source_id":1},
            {"timestamp":"2025-07-01T12:00:00+02:00","temperature":null,"precipitation":2,"sunshine":60,"source_id":1,"fallback_source_ids":{"precipitation":2}},
            {"timestamp":"2025-07-01T12:00:00+02:00","temperature":99,"precipitation":99,"source_id":3},
            {"timestamp":"2025-07-02T00:00:00+02:00","temperature":-10,"precipitation":3,"sunshine":30,"source_id":1},
            {"timestamp":"2025-07-02T12:00:00+02:00","temperature":100,"source_id":3}]
            """;
        // Include a nested, unrecognised property larger than the initial read buffer.
        var metadata = "\"metadata\":{\"padding\":\"" + new string('x', 6000) + "\",\"weather\":[{}]}";
        var json = "{" + (sourcesFirst ? sources + "," + weather : weather + "," + sources) + "," + metadata + "}";
        using var stream = new ChunkedStream(Encoding.UTF8.GetBytes(json), chunkSize);
        var result = await WeatherRangeReader.ReadAsync(stream, new(2025, 7, 1), new(2025, 7, 2));
        var day = Assert.Single(result.Items);
        Assert.Equal(20, day.MeanTemp);
        Assert.Equal(5, day.Precipitation);
        Assert.Equal(1.5, day.SunshineHours);
        Assert.Equal(1, day.TemperatureObservations);
        Assert.Equal(2, day.PrecipitationObservations);
        Assert.Equal(new[] { "Berlin", "Öhringen" }, result.Sources);
    }

    [Fact]
    public async Task LargeYearlyArray_IsConsumedWithinTheItemBufferLimit()
    {
        var first = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.FromHours(1));
        var json = JsonSerializer.Serialize(new MultipleWeatherResponseModel
        {
            Weather = Enumerable.Range(0, 8761).Select(hour => new WeatherModel
            { TimeStamp = first.AddHours(hour), Temperature = 20, Precipitation = 1, SunshineHours = 60 }).ToArray()
        });
        Assert.True(Encoding.UTF8.GetByteCount(json) > 1024 * 1024);
        using var stream = new ChunkedStream(Encoding.UTF8.GetBytes(json), 3079);
        var result = await WeatherRangeReader.ReadAsync(stream, new(2025, 1, 1), new(2026, 1, 1));
        Assert.Equal(365, result.Items.Count);
        Assert.Equal(8760, result.Items.Sum(day => day.PrecipitationObservations));
        Assert.Equal(8760, result.Items.Sum(day => day.Precipitation));
    }

    [Theory]
    [InlineData("{\"weather\":[],\"sources\":[]}")]
    [InlineData("{\"weather\":null,\"sources\":null}")]
    public async Task EmptyResults_ProduceNoSyntheticValues(string json)
    {
        using var stream = new ChunkedStream(Encoding.UTF8.GetBytes(json), 1);
        var result = await WeatherRangeReader.ReadAsync(stream, new(2025, 1, 1), new(2026, 1, 1));
        Assert.Empty(result.Items); Assert.Empty(result.Sources);
    }

    [Theory]
    [InlineData("{\"weather\":[{\"timestamp\":\"2025-01-01T00:00:00Z\"")]
    [InlineData("{\"weather\":{}}")]
    [InlineData("{\"weather\":[]} {}")]
    [InlineData("[]")]
    public async Task InvalidResponses_AreRejectedInsteadOfCachingPartialSummaries(string json)
    {
        using var stream = new ChunkedStream(Encoding.UTF8.GetBytes(json), 7);
        await Assert.ThrowsAnyAsync<JsonException>(() => WeatherRangeReader.ReadAsync(stream, new(2025, 1, 1), new(2026, 1, 1)));
    }

    [Fact]
    public async Task Cancellation_InterruptsAResponseBodyThatStopsProducingBytes()
    {
        using var stream = new BlockedStream();
        using var cancellation = new CancellationTokenSource();
        var reading = WeatherRangeReader.ReadAsync(stream, new(2025, 1, 1), new(2026, 1, 1), cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
    }

    private sealed class ChunkedStream(byte[] bytes, int chunkSize) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, chunkSize)], token);
    }
    private sealed class BlockedStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        { await Task.Delay(Timeout.Infinite, token); return 0; }
    }
}
