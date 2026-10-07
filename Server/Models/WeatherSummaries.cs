namespace Server.Models;

public sealed record DailyWeatherSummary(DateTime Date, double MaxTemp, double MinTemp, double MeanTemp,
    double? Precipitation, double? SunshineHours);

public sealed record HistoricalWeatherSummary(double MaxTemp, double MinTemp, double MeanTemp,
    double? Precipitation, double? SunshineHours, double RecordHigh, int RecordHighYear,
    double RecordLow, int RecordLowYear, int SampleCount, int FirstYear, int LastYear);

public sealed record ClimateMonthSummary(int Month, double RecordHigh, double RecordLow,
    double MonthlyHigh, double MonthlyLow, double MaxTemp, double MinTemp, double MeanTemp,
    double? Precipitation, double? SunshineHours, int SampleCount);

public sealed record WeatherSeries<T>(IReadOnlyList<T> Items, IReadOnlyList<string> Sources, bool IsPartial = false);
