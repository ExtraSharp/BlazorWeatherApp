namespace Server.Options;

public sealed class BrightSkyOptions
{
    public const string SectionName = "BrightSky";

    public string BaseUrl { get; set; } = "https://api.brightsky.dev/";
    public int CurrentWeatherCacheMinutes { get; set; } = 5;
    public int StationCacheHours { get; set; } = 12;
    public int RequestTimeoutSeconds { get; set; } = 30;
    public int HistoricalYears { get; set; } = 20;
    public int MonthlyYears { get; set; } = 20;
    public int ClimateYears { get; set; } = 5;
    public int PastPeriodCacheDays { get; set; } = 30;
    public int CacheSizeLimit { get; set; } = 20000;
    public int MaxConcurrentRequests { get; set; } = 4;
    public int RequestsPerMinute { get; set; } = 120;
    public int ClientRequestsPerMinute { get; set; } = 60;
    public int NegativeCacheSeconds { get; set; } = 60;
    public double DefaultLatitude { get; set; } = 51.04;
    public double DefaultLongitude { get; set; } = 13.74;
    public double StationSearchLatitude { get; set; } = 51.7;
    public double StationSearchLongitude { get; set; } = 10;
    public int StationSearchRadiusMetres { get; set; } = 500000;
    public int EarliestYear { get; set; } = 2010;
}
