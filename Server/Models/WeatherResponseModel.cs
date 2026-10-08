namespace Server.Models;

public sealed class MultipleWeatherResponseModel
{
    [JsonPropertyName("weather")]
    public WeatherModel?[] Weather { get; init; } = [];

    [JsonPropertyName("sources")]
    public Source[] Sources { get; init; } = [];
}

public sealed class WeatherResponseModel
{
    [JsonPropertyName("weather")]
    public WeatherModel? Weather { get; init; }

    [JsonPropertyName("sources")]
    public Source[] Sources { get; init; } = [];
}

public sealed class WeatherModel
{
    [JsonPropertyName("timestamp")]
    public DateTimeOffset TimeStamp { get; init; }

    [JsonPropertyName("source_id")]
    public int SourceId { get; init; }

    [JsonPropertyName("fallback_source_ids")]
    public Dictionary<string, int> FallbackSourceIds { get; init; } = [];

    [JsonPropertyName("temperature")]
    public double? Temperature { get; init; }
    
    [JsonPropertyName("precipitation")]
    public double? Precipitation { get; init; }
    
    [JsonPropertyName("sunshine")]
    public double? SunshineHours { get; init; }

    [JsonPropertyName("icon")]
    public string? Icon { get; init; }

    [JsonPropertyName("condition")]
    public string? Condition { get; init; }

    [JsonPropertyName("dew_point")]
    public double? DewPoint { get; init; }

    [JsonPropertyName("relative_humidity")]
    public double? Humidity { get; init; }

    [JsonPropertyName("cloud_cover")]
    public double? CloudCover { get; init; }
}

public sealed class Source
{
    [JsonPropertyName("id")]
    public int Id { get; init; }

    [JsonPropertyName("dwd_station_id")]
    public string? StationId { get; init; }

    [JsonPropertyName("station_name")]
    public string? StationName { get; init; }

    [JsonPropertyName("distance")]
    public double? Distance { get; init; }

    [JsonPropertyName("observation_type")]
    public string? ObservationType { get; init; }

    [JsonPropertyName("lat")]
    public double? Latitude { get; init; }

    [JsonPropertyName("lon")]
    public double? Longitude { get; init; }
}
