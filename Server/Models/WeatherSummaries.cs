namespace Server.Models;

public sealed record DailyWeatherSummary(DateTime Date, double? MaxTemp, double? MinTemp, double? MeanTemp,
    double? Precipitation, double? SunshineHours)
{
    public int ExpectedIntervals => WeatherTime.ExpectedHourlyIntervals(Date);
    public int TemperatureObservations { get; init; } = MeanTemp.HasValue ? WeatherTime.ExpectedHourlyIntervals(Date) : 0;
    public int PrecipitationObservations { get; init; } = Precipitation.HasValue ? WeatherTime.ExpectedHourlyIntervals(Date) : 0;
    public int SunshineObservations { get; init; } = SunshineHours.HasValue ? WeatherTime.ExpectedHourlyIntervals(Date) : 0;
    public int SunshineNightIntervals { get; init; }
    public IReadOnlyList<string> Sources { get; init; } = [];
    public bool CompletePrecipitation => Precipitation.HasValue && PrecipitationObservations == ExpectedIntervals;
    public bool CompleteSunshine => SunshineHours.HasValue && SunshineObservations + SunshineNightIntervals == ExpectedIntervals;
}

public sealed record HistoricalWeatherSummary(double? MaxTemp, double? MinTemp, double? MeanTemp,
    double? Precipitation, double? SunshineHours, double? RecordHigh, int? RecordHighYear,
    double? RecordLow, int? RecordLowYear, int SampleCount, int FirstYear, int LastYear)
{
    public int TemperatureSampleCount { get; init; } = MeanTemp.HasValue ? SampleCount : 0;
    public int CompletePrecipitationDays { get; init; } = Precipitation.HasValue ? SampleCount : 0;
    public int CompleteSunshineDays { get; init; } = SunshineHours.HasValue ? SampleCount : 0;
}

public sealed record ClimateMonthSummary(int Month, double? RecordHigh, double? RecordLow,
    double? MonthlyHigh, double? MonthlyLow, double? MaxTemp, double? MinTemp, double? MeanTemp,
    double? Precipitation, double? SunshineHours, int SampleCount)
{
    public int ExpectedYears { get; init; }
    public int CompletePrecipitationYears { get; init; }
    public int CompleteSunshineYears { get; init; }
    public double TemperatureCoverage { get; init; }
    public double PrecipitationCoverage { get; init; }
    public double SunshineCoverage { get; init; }
    public bool IsIncomplete => TemperatureCoverage < 1 || PrecipitationCoverage < 1 || SunshineCoverage < 1;
}

public sealed record WeatherSeries<T>(IReadOnlyList<T> Items, IReadOnlyList<string> Sources, bool IsPartial = false);
