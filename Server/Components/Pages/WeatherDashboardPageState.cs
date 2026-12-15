namespace Server.Components.Pages;

internal sealed class WeatherDashboardPageState
{
    internal const string InvalidCoordinatesMessage = "Enter a latitude from -90 to 90 and a longitude from -180 to 180. Use a decimal point or comma.";
    internal const string StationsUnavailableMessage = "Station search is unavailable. Enter coordinates and press Refresh to continue.";
    internal const string DashboardLoadFailedMessage = "Unable to load weather data. Try Refresh again.";
    internal const string ChartLoadFailedMessage = "Unable to load this month's comparison. Try Previous or Next again.";
    public string Latitude { get; set; } = "51.04";
    public string Longitude { get; set; } = "13.74";
    public string? LoadedLatitude { get; private set; }
    public string? LoadedLongitude { get; private set; }
    public IReadOnlyList<WeatherStationOption> StationData { get; private set; } = [];
    public WeatherDashboardSnapshot? Snapshot { get; private set; }
    public string? ErrorMessage { get; private set; }
    public string? StationErrorMessage { get; set; }
    public string? ChartErrorMessage { get; private set; }
    public IReadOnlyList<ChartDataModel> Temperatures { get; private set; } = [];
    public IReadOnlyList<string> ChartSources { get; private set; } = [];
    public string ChartPeriod { get; private set; } = string.Empty;
    public bool ChartPartial { get; private set; }
    public DateTime SelectedMonth { get; private set; }
    public bool IsRefreshing { get; set; }
    public bool IsStationsLoading { get; set; }
    public bool IsMonthNavigationLoading { get; set; }
    public bool IsLocating { get; set; }
    public bool IsCurrentLoading { get; private set; } = true;
    public bool IsHistoricalLoading { get; private set; } = true;
    public bool IsClimateLoading { get; private set; } = true;
    public bool IsChartLoading { get; private set; } = true;
    public bool IsBusy => IsRefreshing || IsMonthNavigationLoading;
    public string StationDisplayName => Snapshot?.StationName ?? "Selected coordinates";
    public string LastUpdatedTime => WeatherTime.FormatUpdated(Snapshot?.LastUpdated);
    public string SelectedMonthLabel => SelectedMonth.ToString("MMMM", WeatherTime.Culture);
    public bool LatitudeInvalid => ErrorMessage == InvalidCoordinatesMessage && ApiService.NormalizeLatitude(Latitude) is null;
    public bool LongitudeInvalid => ErrorMessage == InvalidCoordinatesMessage && ApiService.NormalizeLongitude(Longitude) is null;
    public string? SelectedStationId => TryNormalizeCoordinates(out var lat, out var lon)
        ? StationData.FirstOrDefault(station => station.Latitude.ToString("0.00", CultureInfo.InvariantCulture) == lat &&
            station.Longitude.ToString("0.00", CultureInfo.InvariantCulture) == lon)?.Id : null;

    public void Initialize(DateTime today, BrightSkyOptions? options = null)
    {
        options ??= new();
        Latitude = options.DefaultLatitude.ToString("0.00", CultureInfo.InvariantCulture);
        Longitude = options.DefaultLongitude.ToString("0.00", CultureInfo.InvariantCulture);
        SetSelectedMonth(today);
    }

    public void SetStationOptions(IReadOnlyList<WeatherStationOption> stations) => StationData = stations;
    public void SetStationCoordinates(WeatherStationOption station) => ApplyNormalizedCoordinates(
        station.Latitude.ToString("0.00", CultureInfo.InvariantCulture), station.Longitude.ToString("0.00", CultureInfo.InvariantCulture));
    public void SetSelectedMonth(DateTime date) => SelectedMonth = new(date.Year, date.Month, 1);
    public bool CanGoNext(DateTime today) => SelectedMonth < new DateTime(today.Year, today.Month, 1);
    public void PrepareForDashboardLoad()
    {
        ErrorMessage = null;
        IsCurrentLoading = IsHistoricalLoading = IsClimateLoading = IsChartLoading = true;
    }
    public void MarkSectionLoaded(WeatherDashboardSection section)
    {
        switch (section)
        {
            case WeatherDashboardSection.Current: IsCurrentLoading = false; break;
            case WeatherDashboardSection.Historical: IsHistoricalLoading = false; break;
            case WeatherDashboardSection.Climate: IsClimateLoading = false; break;
            case WeatherDashboardSection.MonthlyChart: IsChartLoading = false; break;
        }
    }
    public void FinishDashboardLoad() => IsCurrentLoading = IsHistoricalLoading = IsClimateLoading = IsChartLoading = false;
    public void ApplyNormalizedCoordinates(string latitude, string longitude) { Latitude = latitude; Longitude = longitude; }
    public bool TryNormalizeCoordinates(out string latitude, out string longitude)
    {
        latitude = ApiService.NormalizeLatitude(Latitude) ?? string.Empty;
        longitude = ApiService.NormalizeLongitude(Longitude) ?? string.Empty;
        return latitude.Length > 0 && longitude.Length > 0;
    }

    public void ApplySnapshot(WeatherDashboardSnapshot snapshot, string? latitude = null, string? longitude = null)
    {
        Snapshot = snapshot;
        LoadedLatitude = latitude ?? Latitude;
        LoadedLongitude = longitude ?? Longitude;
        Temperatures = snapshot.Temperatures;
        ChartSources = snapshot.ChartSources;
        ChartPeriod = snapshot.ChartPeriod;
        ChartPartial = snapshot.ChartPartial;
        ChartErrorMessage = snapshot.ChartError;
        ErrorMessage = null;
    }

    public void SetMonthlyChart(WeatherSeries<DailyWeatherSummary> series, DateTime month, string period)
    {
        SetSelectedMonth(month);
        Temperatures = WeatherService.GroupDayModels(series.Items);
        ChartSources = series.Sources;
        ChartPartial = series.IsPartial;
        ChartPeriod = period;
        ChartErrorMessage = null;
    }

    public void SetChartError(string? message) => ChartErrorMessage = message;
    public void SetError(string? message) => ErrorMessage = message;
    internal static string FormatDayLabel(DateTime date) => date.ToString("dd MMM", WeatherTime.Culture);
}
