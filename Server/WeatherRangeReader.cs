using System.Text.Json;

namespace Server;

// Keep one observation's JSON in memory, then fold it into the daily summaries immediately.
internal sealed class WeatherRangeReader(DateTime start, DateTime endExclusive)
{
    private const int MaximumItemBytes = 1024 * 1024;
    private readonly DailyWeatherAccumulator _days = new(start, endExclusive);
    private readonly HashSet<int> _sourceIds = [];
    private readonly List<Source> _sources = [];
    private JsonReaderState _state;
    private Phase _phase;
    private string? _property;
    private enum Phase { Root, Property, Value, Weather, Sources, Done }

    internal static async Task<WeatherSeries<DailyWeatherSummary>> ReadAsync(Stream stream, DateTime start,
        DateTime endExclusive, CancellationToken token = default)
    {
        var parser = new WeatherRangeReader(start, endExclusive);
        var buffer = new byte[4096];
        var buffered = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (buffered == buffer.Length)
            {
                if (buffer.Length >= MaximumItemBytes) throw new JsonException("An observation or metadata item exceeds the supported size.");
                Array.Resize(ref buffer, buffer.Length * 2);
            }
            var read = await stream.ReadAsync(buffer.AsMemory(buffered), token);
            buffered += read;
            var consumed = parser.Consume(buffer.AsSpan(0, buffered), read == 0);
            buffered -= consumed;
            buffer.AsSpan(consumed, buffered).CopyTo(buffer);
            if (read == 0) break;
        }
        if (parser._phase != Phase.Done) throw new JsonException("The weather response is incomplete.");
        return new(parser._days.Build(), parser._sources.Where(source => parser._sourceIds.Contains(source.Id))
            .Select(source => WeatherDashboardService.NormalizeStationName(source.StationName)).Distinct()
            .Order(StringComparer.Create(WeatherTime.Culture, false)).ToList());
    }

    private int Consume(ReadOnlySpan<byte> bytes, bool final)
    {
        var reader = new Utf8JsonReader(bytes, final, _state);
        while (true)
        {
            var before = reader;
            if (!reader.Read()) break;
            switch (_phase)
            {
                case Phase.Root:
                    Require(reader.TokenType == JsonTokenType.StartObject);
                    _phase = Phase.Property;
                    break;
                case Phase.Property:
                    if (reader.TokenType == JsonTokenType.EndObject) _phase = Phase.Done;
                    else
                    {
                        Require(reader.TokenType == JsonTokenType.PropertyName);
                        _property = reader.GetString();
                        _phase = Phase.Value;
                    }
                    break;
                case Phase.Value:
                    if (_property is "weather" or "sources" && reader.TokenType != JsonTokenType.Null)
                    {
                        Require(reader.TokenType == JsonTokenType.StartArray);
                        _phase = _property == "weather" ? Phase.Weather : Phase.Sources;
                    }
                    else
                    {
                        if (!reader.TrySkip()) return Save(before);
                        _phase = Phase.Property;
                    }
                    break;
                case Phase.Weather:
                case Phase.Sources:
                    if (reader.TokenType == JsonTokenType.EndArray) _phase = Phase.Property;
                    else if (reader.TokenType != JsonTokenType.Null)
                    {
                        Require(reader.TokenType == JsonTokenType.StartObject);
                        var item = reader;
                        if (!reader.TrySkip()) return Save(before);
                        if (_phase == Phase.Weather)
                        {
                            var observation = JsonSerializer.Deserialize<WeatherModel>(ref item, JsonSerializerOptions.Web)!;
                            if (_days.Add(observation))
                            {
                                _sourceIds.Add(observation.SourceId);
                                foreach (var id in observation.FallbackSourceIds.Values) _sourceIds.Add(id);
                            }
                        }
                        else _sources.Add(JsonSerializer.Deserialize<Source>(ref item, JsonSerializerOptions.Web)!);
                    }
                    break;
                default: throw new JsonException("Unexpected content after the weather response.");
            }
        }
        return Save(reader);
    }

    private int Save(Utf8JsonReader reader)
    {
        _state = reader.CurrentState;
        return checked((int)reader.BytesConsumed);
    }
    private static void Require(bool valid)
    {
        if (!valid) throw new JsonException("The weather response has an unexpected structure.");
    }
}
