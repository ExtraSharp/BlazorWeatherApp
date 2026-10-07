namespace Server;

public sealed class WeatherService(ApiService apiService, TimeProvider timeProvider, WeatherCache cache,
    IOptions<BrightSkyOptions> options, ILogger<WeatherService> logger)
{
    private readonly BrightSkyOptions _options = options.Value;
    public DateTime Today => WeatherTime.Today(timeProvider);

    public async Task<WeatherSeries<DailyWeatherSummary>> GetWeatherDataForDisplay(string latitude, string longitude,
        CancellationToken cancellationToken = default)
    {
        var today = Today;
        var data = await GetMonthSamples(latitude, longitude, today, _options.HistoricalYears, true, cancellationToken);
        // Match each actual anniversary: February 28 is the stated fallback in non-leap years.
        return data with { Items = data.Items.Where(day => day.Date == today.AddYears(day.Date.Year - today.Year)).ToList() };
    }

    public Task<WeatherSeries<DailyWeatherSummary>> GetChartDataForDisplay(string latitude, string longitude,
        DateTime? targetDate = null, CancellationToken cancellationToken = default) =>
        GetMonthSamples(latitude, longitude, targetDate ?? Today, _options.MonthlyYears, false, cancellationToken);

    private async Task<WeatherSeries<DailyWeatherSummary>> GetMonthSamples(string latitude, string longitude,
        DateTime target, int count, bool previousYearsOnly, CancellationToken token)
    {
        var (lat, lon) = ApiService.NormalizeCoordinates(latitude, longitude);
        var start = new DateTime(target.Year, target.Month, 1);
        if (previousYearsOnly || start.AddMonths(1) > Today) start = start.AddYears(-1);
        var tasks = Enumerable.Range(0, count).Select(offset => start.AddYears(-offset))
            .Where(date => date.Year >= _options.EarliestYear)
            .Select(date => FetchProcessedRange(lat, lon, date, date.AddMonths(1), token)).ToArray();
        return Combine(await Task.WhenAll(tasks));
    }

    public async Task<WeatherSeries<ClimateMonthSummary>> GetClimateChartData(string latitude, string longitude,
        CancellationToken cancellationToken = default)
    {
        var (lat, lon) = ApiService.NormalizeCoordinates(latitude, longitude);
        var tasks = Enumerable.Range(1, _options.ClimateYears).Select(offset => Today.Year - offset)
            .Where(year => year >= _options.EarliestYear)
            .Select(year => FetchProcessedRange(lat, lon, new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), cancellationToken));
        var combined = Combine(await Task.WhenAll(tasks));
        return new(BuildClimateChartData(combined.Items), combined.Sources, combined.IsPartial);
    }

    private async Task<WeatherSeries<DailyWeatherSummary>?> FetchProcessedRange(string lat, string lon,
        DateTime start, DateTime endExclusive, CancellationToken token)
    {
        try
        {
            return await cache.GetOrCreateAsync($"days:{lat}:{lon}:{start:yyyy-MM-dd}:{endExclusive:yyyy-MM-dd}",
                TimeSpan.FromDays(_options.PastPeriodCacheDays), async ct =>
                {
                    var response = await apiService.GetWeatherRangeData(start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        endExclusive.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), lat, lon, ct);
                    if (response is null) return new WeatherSeries<DailyWeatherSummary>([], []);
                    var observations = response.Weather.OfType<WeatherModel>()
                        .Where(row => TimeZoneInfo.ConvertTime(row.TimeStamp, WeatherTime.Zone).DateTime >= start &&
                            TimeZoneInfo.ConvertTime(row.TimeStamp, WeatherTime.Zone).DateTime <= endExclusive)
                        .DistinctBy(row => row.TimeStamp).ToList();
                    var ids = observations.SelectMany(row => row.FallbackSourceIds.Values.Prepend(row.SourceId)).ToHashSet();
                    var sources = response.Sources.Where(source => ids.Contains(source.Id))
                        .Select(source => WeatherDashboardService.NormalizeStationName(source.StationName)).Distinct().Order().ToList();
                    return new WeatherSeries<DailyWeatherSummary>(CreateDayModels(observations, start, endExclusive), sources);
                }, result => 1 + result.Items.Count + result.Sources.Count, token,
                cacheDuration: result => result.Items.Count == 0 ? TimeSpan.FromSeconds(_options.NegativeCacheSeconds) : TimeSpan.FromDays(_options.PastPeriodCacheDays));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Unable to load observations for {Start} to {End}", start, endExclusive);
            return null;
        }
    }

    private static WeatherSeries<DailyWeatherSummary> Combine(WeatherSeries<DailyWeatherSummary>?[] ranges)
    {
        if (ranges.Length > 0 && ranges.All(range => range is null))
            throw new HttpRequestException("Unable to load historical observations. Please try Refresh again.");
        var available = ranges.OfType<WeatherSeries<DailyWeatherSummary>>().ToList();
        return new(available.SelectMany(range => range.Items).OrderBy(day => day.Date).ToList(),
            available.SelectMany(range => range.Sources).Distinct().Order().ToList(), ranges.Any(range => range is null));
    }

    internal static IReadOnlyList<DailyWeatherSummary> CreateDayModels(IEnumerable<WeatherModel> observations,
        DateTime? start = null, DateTime? endExclusive = null)
    {
        var allRows = observations.ToList();
        // Rain and sunshine describe the preceding hour. The midnight interval belongs to yesterday.
        var intervals = allRows.GroupBy(row => WeatherTime.LocalDate(row.TimeStamp.AddTicks(-1)))
            .ToDictionary(group => group.Key, group => group.ToList());
        return allRows.Where(row => (!start.HasValue || WeatherTime.LocalDate(row.TimeStamp) >= start) &&
                (!endExclusive.HasValue || WeatherTime.LocalDate(row.TimeStamp) < endExclusive))
            .GroupBy(row => WeatherTime.LocalDate(row.TimeStamp)).OrderBy(group => group.Key)
            .Select(group =>
            {
                var rows = group.ToList();
                var temperatures = rows.Select(row => row.Temperature).Where(value => value.HasValue && double.IsFinite(value.Value))
                    .Select(value => value!.Value).ToList();
                var intervalRows = intervals.GetValueOrDefault(group.Key) ?? [];
                return temperatures.Count == 0 ? null : new DailyWeatherSummary(group.Key,
                    temperatures.Max(), temperatures.Min(), temperatures.Average(),
                    SumKnown(intervalRows.Select(row => row.Precipitation)), SumKnown(intervalRows.Select(row => row.SunshineHours)) / 60);
            }).OfType<DailyWeatherSummary>().ToList();
    }

    internal static IReadOnlyList<ChartDataModel> GroupDayModels(IEnumerable<DailyWeatherSummary> days) =>
        days.GroupBy(day => day.Date.Day).OrderBy(group => group.Key).Select(group => new ChartDataModel
        {
            X = group.Key.ToString(CultureInfo.InvariantCulture),
            High = group.Average(day => day.MaxTemp), Low = group.Average(day => day.MinTemp),
            Mean = group.Average(day => day.MeanTemp), Precipitation = AverageKnown(group.Select(day => day.Precipitation))
        }).ToList();

    internal static IReadOnlyList<ClimateMonthSummary> BuildClimateChartData(IEnumerable<DailyWeatherSummary> days) =>
        days.GroupBy(day => day.Date.Month).OrderBy(month => month.Key).Select(month =>
        {
            var years = month.GroupBy(day => day.Date.Year).Select(year => new
            {
                High = year.Max(day => day.MaxTemp), Low = year.Min(day => day.MinTemp),
                Max = year.Average(day => day.MaxTemp), Min = year.Average(day => day.MinTemp),
                Mean = year.Average(day => day.MeanTemp), Rain = SumKnown(year.Select(day => day.Precipitation)),
                Sunshine = SumKnown(year.Select(day => day.SunshineHours))
            }).ToList();
            return new ClimateMonthSummary(month.Key, years.Max(year => year.High), years.Min(year => year.Low),
                years.Average(year => year.High), years.Average(year => year.Low), years.Average(year => year.Max),
                years.Average(year => year.Min), years.Average(year => year.Mean),
                AverageKnown(years.Select(year => year.Rain)), AverageKnown(years.Select(year => year.Sunshine)), years.Count);
        }).ToList();

    internal static double? AverageKnown(IEnumerable<double?> values)
    {
        var known = values.Where(value => value.HasValue && double.IsFinite(value.Value)).Select(value => value!.Value).ToList();
        return known.Count == 0 ? null : known.Average();
    }

    internal static double? SumKnown(IEnumerable<double?> values)
    {
        var known = values.Where(value => value.HasValue && double.IsFinite(value.Value)).Select(value => value!.Value).ToList();
        return known.Count == 0 ? null : known.Sum();
    }

    public string ClimatePeriod
    {
        get
        {
            var first = Math.Max(_options.EarliestYear, Today.Year - _options.ClimateYears);
            return $"{first}–{Today.Year - 1} · {Math.Max(0, Today.Year - first)} complete years";
        }
    }
    public string ChartPeriod(DateTime month)
    {
        var latest = new DateTime(month.Year, month.Month, 1).AddMonths(1) > Today ? month.Year - 1 : month.Year;
        return $"{Math.Max(_options.EarliestYear, latest - _options.MonthlyYears + 1)}–{latest} · completed months";
    }
}
