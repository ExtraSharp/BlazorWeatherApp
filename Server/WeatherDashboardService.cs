namespace Server;

public sealed class WeatherDashboardService(ApiService apiService, WeatherService weatherService,
    IOptions<BrightSkyOptions> options, TimeProvider timeProvider, ILogger<WeatherDashboardService> logger) : IDisposable
{
    // A Blazor circuit bypasses ordinary HTTP middleware for component events; limit actions here too.
    private readonly System.Threading.RateLimiting.FixedWindowRateLimiter _loads = new(new()
    {
        PermitLimit = options.Value.DashboardLoadsPerMinute, Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0, AutoReplenishment = true
    });

    public async Task<IReadOnlyList<WeatherStationOption>> GetStationOptionsAsync(CancellationToken cancellationToken = default)
    {
        var response = await apiService.GetAllWeatherStations(cancellationToken);
        return (response?.Sources ?? []).Where(station => !string.IsNullOrWhiteSpace(station.StationId) &&
                string.Equals(station.ObservationType, "synop", StringComparison.OrdinalIgnoreCase))
            .Select(station => new WeatherStationOption
            {
                Id = station.StationId!, Text = NormalizeStationName(station.StationName),
                Latitude = station.Latitude, Longitude = station.Longitude
            }).DistinctBy(station => station.Id).OrderBy(station => station.Text, StringComparer.Ordinal).ToList();
    }

    public async Task<WeatherDashboardSnapshot> GetDashboardAsync(string latitude, string longitude,
        DateTime selectedMonth, CancellationToken cancellationToken = default)
    {
        CheckLoadBudget();
        ApiService.NormalizeCoordinates(latitude, longitude);
        var currentTask = LoadSection(() => apiService.GetCurrentWeatherData(latitude, longitude, cancellationToken), "current conditions", cancellationToken);
        var historicalTask = LoadSection<WeatherSeries<DailyWeatherSummary>>(async () => await weatherService.GetWeatherDataForDisplay(latitude, longitude, cancellationToken), "historical comparison", cancellationToken);
        var chartTask = LoadSection<WeatherSeries<DailyWeatherSummary>>(async () => await weatherService.GetChartDataForDisplay(latitude, longitude, selectedMonth, cancellationToken), "monthly comparison", cancellationToken);
        var climateTask = LoadSection<WeatherSeries<ClimateMonthSummary>>(async () => await weatherService.GetClimateChartData(latitude, longitude, cancellationToken), "monthly summary", cancellationToken);
        await Task.WhenAll(currentTask, historicalTask, chartTask, climateTask);
        var current = await currentTask;
        var historical = await historicalTask;
        var chart = await chartTask;
        var climate = await climateTask;
        var weather = current.Data?.Weather;
        return new WeatherDashboardSnapshot
        {
            CurrentWeather = current.Data, HistoricalAverages = CreateHistoricalAverages(historical.Data?.Items ?? []),
            Temperatures = WeatherService.GroupDayModels(chart.Data?.Items ?? []),
            HeatMapData = climate.Data?.Items.Count > 0 ? CreateHeatMapData(climate.Data.Items) : null,
            StationName = current.Data?.Sources.FirstOrDefault(source => source.Id == weather?.SourceId)?.StationName?.Trim() ?? "Selected coordinates",
            LastUpdated = weather?.TimeStamp,
            CurrentError = current.Error, HistoricalError = historical.Error, ChartError = chart.Error, ClimateError = climate.Error,
            HistoricalSources = historical.Data?.Sources ?? [], ChartSources = chart.Data?.Sources ?? [], ClimateSources = climate.Data?.Sources ?? [],
            HistoricalPartial = historical.Data?.IsPartial ?? false, ChartPartial = chart.Data?.IsPartial ?? false,
            ClimatePartial = climate.Data?.IsPartial ?? false, ClimatePeriod = weatherService.ClimatePeriod,
            ChartPeriod = weatherService.ChartPeriod(selectedMonth)
        };
    }

    public Task<WeatherSeries<DailyWeatherSummary>> GetMonthlyChartAsync(string latitude, string longitude,
        DateTime selectedMonth, CancellationToken cancellationToken = default)
    {
        CheckLoadBudget();
        if (selectedMonth > WeatherTime.Today(timeProvider)) throw new ArgumentOutOfRangeException(nameof(selectedMonth));
        return weatherService.GetChartDataForDisplay(latitude, longitude, selectedMonth, cancellationToken);
    }

    private void CheckLoadBudget()
    {
        using var lease = _loads.AttemptAcquire();
        if (!lease.IsAcquired) throw new WeatherRequestLimitException("Too many refreshes. Please wait a minute and try again.");
    }

    private async Task<(T? Data, string? Error)> LoadSection<T>(Func<Task<T?>> load, string section, CancellationToken token) where T : class
    {
        try { return (await load(), null); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Unable to load {Section}", section);
            return (null, exception is WeatherRequestLimitException ? exception.Message : $"Unable to load {section}. Try Refresh again.");
        }
    }

    internal static HistoricalWeatherSummary? CreateHistoricalAverages(IReadOnlyList<DailyWeatherSummary> days)
    {
        if (days.Count == 0) return null;
        var high = days.MaxBy(day => day.MaxTemp)!;
        var low = days.MinBy(day => day.MinTemp)!;
        return new(days.Average(day => day.MaxTemp), days.Average(day => day.MinTemp), days.Average(day => day.MeanTemp),
            WeatherService.AverageKnown(days.Select(day => day.Precipitation)), WeatherService.AverageKnown(days.Select(day => day.SunshineHours)),
            high.MaxTemp, high.Date.Year, low.MinTemp, low.Date.Year, days.Count, days.Min(day => day.Date.Year), days.Max(day => day.Date.Year));
    }

    internal static double?[,] CreateHeatMapData(IReadOnlyList<ClimateMonthSummary> months)
    {
        var matrix = new double?[13, 9];
        foreach (var month in months)
        {
            double?[] row = [month.RecordLow, month.Precipitation, month.SunshineHours, month.MonthlyLow,
                month.MinTemp, month.MeanTemp, month.MaxTemp, month.MonthlyHigh, month.RecordHigh];
            for (var j = 0; j < row.Length; j++) matrix[month.Month - 1, j] = Round(row[j]);
        }
        if (months.Count == 0) return matrix;
        matrix[12, 0] = Round(months.Min(month => month.RecordLow));
        matrix[12, 8] = Round(months.Max(month => month.RecordHigh));
        // Annual totals/means require all twelve months; never imply a complete year from sparse data.
        if (months.Select(month => month.Month).Distinct().Count() == 12)
        {
            for (var j = 1; j <= 7; j++)
            {
                var values = months.Select(month => (double?)(j switch
                {
                    1 => month.Precipitation, 2 => month.SunshineHours, 3 => month.MonthlyLow,
                    4 => month.MinTemp, 5 => month.MeanTemp, 6 => month.MaxTemp, _ => month.MonthlyHigh
                })).ToList();
                matrix[12, j] = values.All(value => value.HasValue)
                    ? Round(j is 1 or 2 ? values.Sum(value => value!.Value) : values.Average(value => value!.Value)) : null;
            }
        }
        return matrix;
    }

    internal static string MapIcon(string? icon) => icon?.ToLowerInvariant() switch
    {
        "clear-day" => "sunny", "partly-cloudy-day" => "partly-cloudy", "partly-cloudy-night" => "cloudy-night",
        "rain" or "rainy" => "rainy", "clear-night" => "clear-night", "cloudy" => "cloudy",
        "thunderstorm" => "thunderstorm", "fog" => "fog", "wind" => "wind", "sleet" => "sleet",
        "snow" => "snow", "hail" => "hail", _ => "unknown"
    };

    internal static string NormalizeStationName(string? name) => string.IsNullOrWhiteSpace(name)
        ? "Unknown station" : WeatherTime.Culture.TextInfo.ToTitleCase(name.Trim().ToLowerInvariant());
    private static double? Round(double? value) => value.HasValue && double.IsFinite(value.Value) ? Math.Round(value.Value, 1) : null;
    public void Dispose() => _loads.Dispose();
}
