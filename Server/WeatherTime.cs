namespace Server;

public static class WeatherTime
{
    public const string ZoneId = "Europe/Berlin";
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById(ZoneId);
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-GB");
    public static DateTime Today(TimeProvider clock) => TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Zone).Date;
    public static DateTime LocalDate(DateTimeOffset timestamp) => TimeZoneInfo.ConvertTime(timestamp, Zone).Date;
    public static int ExpectedHourlyIntervals(DateTime date) => (int)(
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(date.Date.AddDays(1), DateTimeKind.Unspecified), Zone) -
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(date.Date, DateTimeKind.Unspecified), Zone)).TotalHours;
    public static string FormatUpdated(DateTimeOffset? timestamp) => timestamp.HasValue
        ? TimeZoneInfo.ConvertTime(timestamp.Value, Zone).ToString("dd MMM yyyy, HH:mm", Culture) + " (Berlin)"
        : "Not available";
}
