namespace Server.Models;

public enum WeatherDashboardSection { Current, Historical, MonthlyChart, Climate }

public sealed record WeatherDashboardSnapshot
{
    public WeatherResponseModel? CurrentWeather { get; init; }
    public HistoricalWeatherSummary? HistoricalAverages { get; init; }
    public IReadOnlyList<ChartDataModel> Temperatures { get; init; } = [];
    public double?[,]? HeatMapData { get; init; }
    public string StationName { get; init; } = "Selected coordinates";
    public DateTimeOffset? LastUpdated { get; init; }
    public string? CurrentError { get; init; }
    public string? HistoricalError { get; init; }
    public string? ClimateError { get; init; }
    public string? ChartError { get; init; }
    public IReadOnlyList<string> HistoricalSources { get; init; } = [];
    public IReadOnlyList<string> ClimateSources { get; init; } = [];
    public IReadOnlyList<ClimateMonthSummary> ClimateMonths { get; init; } = [];
    public IReadOnlyList<string> ChartSources { get; init; } = [];
    public bool HistoricalPartial { get; init; }
    public bool ClimatePartial { get; init; }
    public bool ChartPartial { get; init; }
    public string ClimatePeriod { get; init; } = string.Empty;
    public string ChartPeriod { get; init; } = string.Empty;
}
