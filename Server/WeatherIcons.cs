namespace Server;

internal readonly record struct WeatherIcon(string FileName, string Description);

internal static class WeatherIcons
{
    internal static WeatherIcon Map(string? icon) => icon?.ToLowerInvariant() switch
    {
        "clear-day" => new("sunny.png", "Clear sky"),
        "partly-cloudy-day" => new("partly-cloudy.png", "Partly cloudy"),
        "partly-cloudy-night" => new("cloudy-night.png", "Partly cloudy at night"),
        "rain" or "rainy" => new("rainy.png", "Rain"),
        "clear-night" => new("clear-night.png", "Clear sky at night"),
        "cloudy" => new("cloudy.png", "Cloudy"),
        "thunderstorm" => new("thunderstorm.png", "Thunderstorm"),
        "fog" => new("fog.svg", "Fog"), "wind" => new("wind.svg", "Wind"),
        "sleet" => new("sleet.svg", "Sleet"), "snow" => new("snow.svg", "Snow"),
        "hail" => new("hail.svg", "Hail"), _ => new("unknown.svg", "Weather condition unavailable")
    };
}
