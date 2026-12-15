namespace Server;

internal static class WeatherFormatting
{
    public static string Number(double? value) => value.HasValue && double.IsFinite(value.Value)
        ? value.Value.ToString("F1", WeatherTime.Culture) : "n/a";
    public static string Measurement(double? value, string unit) => value.HasValue && double.IsFinite(value.Value)
        ? Number(value) + (unit == "%" ? "" : " ") + unit : "n/a";
    public static string Record(double? value, int? year) => value.HasValue && year.HasValue
        ? $"{Measurement(value, "°C")} ({year})" : "n/a";
}
