namespace Server.Models;

public sealed class WeatherStationOption
{
    public string Id { get; init; } = string.Empty;
    public string Text { get; init; } = string.Empty;
    public double Latitude { get; init; }
    public double Longitude { get; init; }
}
