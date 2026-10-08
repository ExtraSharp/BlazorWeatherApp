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
            day.SourceIds.Add(FieldSource(observation, "temperature"));
        }
        // Accumulations describe the preceding hour, including the final midnight at the range boundary.
        if (GetDay(WeatherTime.LocalDate(observation.TimeStamp.AddTicks(-1))) is { } interval)
        {
            if (Known(observation.Precipitation))
            { interval.Rain += observation.Precipitation!.Value; interval.RainCount++; interval.SourceIds.Add(FieldSource(observation, "precipitation")); }
            if (Known(observation.SunshineHours))
            { interval.Sunshine += observation.SunshineHours!.Value; interval.SunshineCount++; interval.SourceIds.Add(FieldSource(observation, "sunshine")); }
            else if (observation.SunshineHours is null)
                interval.NullSunshine.Add((observation.TimeStamp, FieldSource(observation, "sunshine")));
        }
        return true;
    }

    public IReadOnlyList<DailyWeatherSummary> Build(IReadOnlyDictionary<int, Source>? sources = null)
    {
        var names = sources?.ToDictionary(item => item.Key, item => WeatherDashboardService.NormalizeStationName(item.Value.StationName));
        return _days.OrderBy(item => item.Key).Select(item =>
        {
            var day = item.Value;
            var ids = new HashSet<int>(day.SourceIds);
            var nightIntervals = 0;
            foreach (var (end, id) in day.NullSunshine)
                if (sources is not null && sources.TryGetValue(id, out var station) && SolarPosition.IsEntireIntervalNight(end, station))
                { nightIntervals++; ids.Add(id); }
            return new DailyWeatherSummary(item.Key, day.High, day.Low,
                day.TemperatureCount == 0 ? null : day.TemperatureSum / day.TemperatureCount,
                day.RainCount == 0 ? null : day.Rain,
                day.SunshineCount + nightIntervals == 0 ? null : day.Sunshine / 60)
            {
                TemperatureObservations = day.TemperatureCount, PrecipitationObservations = day.RainCount,
                SunshineObservations = day.SunshineCount, SunshineNightIntervals = nightIntervals,
                Sources = names is null ? [] : ids.Where(names.ContainsKey).Select(id => names[id]).Distinct()
                    .Order(StringComparer.Create(WeatherTime.Culture, false)).ToArray()
            };
        }).Where(day => day.MeanTemp.HasValue || day.Precipitation.HasValue || day.SunshineHours.HasValue).ToList();
    }

    private static int FieldSource(WeatherModel observation, string field) =>
        observation.FallbackSourceIds is { } fallbacks && fallbacks.TryGetValue(field, out var id) ? id : observation.SourceId;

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
        public HashSet<int> SourceIds { get; } = [];
        public List<(DateTimeOffset End, int SourceId)> NullSunshine { get; } = [];
    }
}
