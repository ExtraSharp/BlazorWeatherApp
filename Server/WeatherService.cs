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
        var years = Enumerable.Range(1, _options.ClimateYears).Select(offset => Today.Year - offset)
            .Where(year => year >= _options.EarliestYear).ToArray();
        var tasks = years.Select(year => FetchProcessedRange(lat, lon, new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), cancellationToken));
        var combined = Combine(await Task.WhenAll(tasks));
        var months = BuildClimateChartData(combined.Items, years).ToList();
        if (months.Count > 0)
            foreach (var missing in Enumerable.Range(1, 12).Except(months.Select(month => month.Month)).ToArray())
                months.Add(new(missing, null, null, null, null, null, null, null, null, null, 0) { ExpectedYears = years.Length });
        return new(months.OrderBy(month => month.Month).ToList(), combined.Sources, combined.IsPartial);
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
        var accumulator = new DailyWeatherAccumulator(start, endExclusive);
        foreach (var observation in observations) accumulator.Add(observation);
        return accumulator.Build();
    }

    internal static IReadOnlyList<ChartDataModel> GroupDayModels(IEnumerable<DailyWeatherSummary> days) =>
        days.GroupBy(day => day.Date.Day).OrderBy(group => group.Key).Select(group => new ChartDataModel
        {
            X = group.Key.ToString(CultureInfo.InvariantCulture),
            High = AverageKnown(group.Select(day => day.MaxTemp)), Low = AverageKnown(group.Select(day => day.MinTemp)),
            Mean = AverageKnown(group.Select(day => day.MeanTemp)),
            Precipitation = AverageKnown(group.Where(day => day.CompletePrecipitation).Select(day => day.Precipitation))
        }).ToList();

    internal static IReadOnlyList<ClimateMonthSummary> BuildClimateChartData(IEnumerable<DailyWeatherSummary> days, IReadOnlyList<int>? expectedYears = null) =>
        days.GroupBy(day => day.Date.Month).OrderBy(month => month.Key).Select(month =>
        {
            var years = month.GroupBy(day => day.Date.Year).Select(year => new
            {
                High = year.Max(day => day.MaxTemp), Low = year.Min(day => day.MinTemp),
                Max = AverageKnown(year.Select(day => day.MaxTemp)), Min = AverageKnown(year.Select(day => day.MinTemp)),
                Mean = AverageKnown(year.Select(day => day.MeanTemp)),
                Rain = year.Count() == DateTime.DaysInMonth(year.Key, month.Key) && year.All(day => day.CompletePrecipitation)
                    ? SumKnown(year.Select(day => day.Precipitation)) : null,
                Sunshine = year.Count() == DateTime.DaysInMonth(year.Key, month.Key) && year.All(day => day.CompleteSunshine)
                    ? SumKnown(year.Select(day => day.SunshineHours)) : null
            }).ToList();
            var requestedYears = expectedYears ?? month.Select(day => day.Date.Year).Distinct().ToArray();
            var expectedHours = requestedYears.Sum(year => Enumerable.Range(1, DateTime.DaysInMonth(year, month.Key))
                .Sum(day => WeatherTime.ExpectedHourlyIntervals(new(year, month.Key, day))));
            double Coverage(int observations) => expectedHours == 0 ? 0 : Math.Clamp((double)observations / expectedHours, 0, 1);
            return new ClimateMonthSummary(month.Key, years.Max(year => year.High), years.Min(year => year.Low),
                AverageKnown(years.Select(year => year.High)), AverageKnown(years.Select(year => year.Low)), AverageKnown(years.Select(year => year.Max)),
                AverageKnown(years.Select(year => year.Min)), AverageKnown(years.Select(year => year.Mean)),
                AverageKnown(years.Select(year => year.Rain)), AverageKnown(years.Select(year => year.Sunshine)), years.Count)
            {
                ExpectedYears = requestedYears.Count, CompletePrecipitationYears = years.Count(year => year.Rain.HasValue),
                CompleteSunshineYears = years.Count(year => year.Sunshine.HasValue),
                TemperatureCoverage = Coverage(month.Sum(day => day.TemperatureObservations)),
                PrecipitationCoverage = Coverage(month.Sum(day => day.PrecipitationObservations)),
                SunshineCoverage = Coverage(month.Sum(day => day.SunshineObservations))
            };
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
            return $"{first}–{Today.Year - 1} · {Math.Max(0, Today.Year - first)} calendar years";
        }
    }
    public string ChartPeriod(DateTime month)
    {
        var latest = new DateTime(month.Year, month.Month, 1).AddMonths(1) > Today ? month.Year - 1 : month.Year;
        return $"{Math.Max(_options.EarliestYear, latest - _options.MonthlyYears + 1)}–{latest} · completed months";
    }
}
