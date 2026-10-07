namespace Server;

public sealed class WeatherDashboardService(ApiService apiService, WeatherService weatherService,
    TimeProvider timeProvider, ILogger<WeatherDashboardService> logger)
{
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
        DateTime selectedMonth, CancellationToken cancellationToken = default,
        Func<WeatherDashboardSnapshot, WeatherDashboardSection, Task>? onSectionLoaded = null)
    {
        ApiService.NormalizeCoordinates(latitude, longitude);
        var snapshot = new WeatherDashboardSnapshot
        {
            ClimatePeriod = weatherService.ClimatePeriod, ChartPeriod = weatherService.ChartPeriod(selectedMonth)
        };
        using var publication = new SemaphoreSlim(1, 1);
        async Task Publish(WeatherDashboardSection section, Func<WeatherDashboardSnapshot, WeatherDashboardSnapshot> update)
        {
            await publication.WaitAsync(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                snapshot = update(snapshot);
                if (onSectionLoaded is not null) await onSectionLoaded(snapshot, section);
            }
            finally { publication.Release(); }
        }
        async Task Current()
        {
            var result = await LoadSection(() => apiService.GetCurrentWeatherData(latitude, longitude, cancellationToken), "current conditions", cancellationToken);
            var weather = result.Data?.Weather;
            await Publish(WeatherDashboardSection.Current, value => value with
            {
                CurrentWeather = result.Data, CurrentError = result.Error, LastUpdated = weather?.TimeStamp,
                StationName = result.Data?.Sources.FirstOrDefault(source => source.Id == weather?.SourceId)?.StationName?.Trim() ?? "Selected coordinates"
            });
        }
        async Task Historical()
        {
            var result = await LoadSection<WeatherSeries<DailyWeatherSummary>>(async () => await weatherService.GetWeatherDataForDisplay(latitude, longitude, cancellationToken), "historical comparison", cancellationToken);
            await Publish(WeatherDashboardSection.Historical, value => value with
            {
                HistoricalAverages = CreateHistoricalAverages(result.Data?.Items ?? []), HistoricalError = result.Error,
                HistoricalSources = result.Data?.Sources ?? [], HistoricalPartial = result.Data?.IsPartial ?? false
            });
        }
        async Task Chart()
        {
            var result = await LoadSection<WeatherSeries<DailyWeatherSummary>>(async () => await weatherService.GetChartDataForDisplay(latitude, longitude, selectedMonth, cancellationToken), "monthly comparison", cancellationToken);
            await Publish(WeatherDashboardSection.MonthlyChart, value => value with
            {
                Temperatures = WeatherService.GroupDayModels(result.Data?.Items ?? []), ChartError = result.Error,
                ChartSources = result.Data?.Sources ?? [], ChartPartial = result.Data?.IsPartial ?? false
            });
        }
        async Task Climate()
        {
            var result = await LoadSection<WeatherSeries<ClimateMonthSummary>>(async () => await weatherService.GetClimateChartData(latitude, longitude, cancellationToken), "monthly summary", cancellationToken);
            await Publish(WeatherDashboardSection.Climate, value => value with
            {
                HeatMapData = result.Data?.Items.Count > 0 ? CreateHeatMapData(result.Data.Items) : null, ClimateError = result.Error,
                ClimateSources = result.Data?.Sources ?? [], ClimatePartial = result.Data?.IsPartial ?? false,
                ClimateMonths = result.Data?.Items ?? []
            });
        }
        await Task.WhenAll(Current(), Historical(), Chart(), Climate());
        return snapshot;
    }

    public Task<WeatherSeries<DailyWeatherSummary>> GetMonthlyChartAsync(string latitude, string longitude,
        DateTime selectedMonth, CancellationToken cancellationToken = default)
    {
        if (selectedMonth > WeatherTime.Today(timeProvider)) throw new ArgumentOutOfRangeException(nameof(selectedMonth));
        return weatherService.GetChartDataForDisplay(latitude, longitude, selectedMonth, cancellationToken);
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
        var high = days.Where(day => day.MaxTemp.HasValue).MaxBy(day => day.MaxTemp);
        var low = days.Where(day => day.MinTemp.HasValue).MinBy(day => day.MinTemp);
        return new(WeatherService.AverageKnown(days.Select(day => day.MaxTemp)), WeatherService.AverageKnown(days.Select(day => day.MinTemp)), WeatherService.AverageKnown(days.Select(day => day.MeanTemp)),
            WeatherService.AverageKnown(days.Where(day => day.CompletePrecipitation).Select(day => day.Precipitation)),
            WeatherService.AverageKnown(days.Where(day => day.CompleteSunshine).Select(day => day.SunshineHours)),
            high?.MaxTemp, high?.Date.Year, low?.MinTemp, low?.Date.Year, days.Count, days.Min(day => day.Date.Year), days.Max(day => day.Date.Year));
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
}
