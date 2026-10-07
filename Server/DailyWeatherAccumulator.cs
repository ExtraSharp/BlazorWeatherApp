namespace Server;

internal sealed class DailyWeatherAccumulator(DateTime? start = null, DateTime? endExclusive = null)
{
    private readonly Dictionary<DateTime, Day> _days = [];
    private readonly HashSet<DateTimeOffset> _timestamps = [];

    public bool Add(WeatherModel observation)
    {
        var local = TimeZoneInfo.ConvertTime(observation.TimeStamp, WeatherTime.Zone).DateTime;
        if (start.HasValue && local < start || endExclusive.HasValue && local > endExclusive || !_timestamps.Add(observation.TimeStamp)) return false;
        if (GetDay(local.Date) is { } day && Known(observation.Temperature))
        {
            day.High = day.High.HasValue ? Math.Max(day.High.Value, observation.Temperature!.Value) : observation.Temperature;
            day.Low = day.Low.HasValue ? Math.Min(day.Low.Value, observation.Temperature!.Value) : observation.Temperature;
            day.TemperatureSum += observation.Temperature!.Value;
            day.TemperatureCount++;
        }
        // Accumulations describe the preceding hour, including the final midnight at the range boundary.
        if (GetDay(WeatherTime.LocalDate(observation.TimeStamp.AddTicks(-1))) is { } interval)
        {
            if (Known(observation.Precipitation)) { interval.Rain += observation.Precipitation!.Value; interval.RainCount++; }
            if (Known(observation.SunshineHours)) { interval.Sunshine += observation.SunshineHours!.Value; interval.SunshineCount++; }
        }
        return true;
    }

    public IReadOnlyList<DailyWeatherSummary> Build() => _days.OrderBy(item => item.Key)
        .Where(item => item.Value.TemperatureCount + item.Value.RainCount + item.Value.SunshineCount > 0)
        .Select(item => new DailyWeatherSummary(item.Key, item.Value.High, item.Value.Low,
            item.Value.TemperatureCount == 0 ? null : item.Value.TemperatureSum / item.Value.TemperatureCount,
            item.Value.RainCount == 0 ? null : item.Value.Rain,
            item.Value.SunshineCount == 0 ? null : item.Value.Sunshine / 60)
        {
            TemperatureObservations = item.Value.TemperatureCount,
            PrecipitationObservations = item.Value.RainCount,
            SunshineObservations = item.Value.SunshineCount
        }).ToList();

    private Day? GetDay(DateTime date)
    {
        if (start.HasValue && date < start || endExclusive.HasValue && date >= endExclusive) return null;
        if (!_days.TryGetValue(date, out var day)) _days[date] = day = new();
        return day;
    }
    private static bool Known(double? value) => value.HasValue && double.IsFinite(value.Value);
    private sealed class Day
    {
        public double? High, Low;
        public double TemperatureSum, Rain, Sunshine;
        public int TemperatureCount, RainCount, SunshineCount;
    }
}
