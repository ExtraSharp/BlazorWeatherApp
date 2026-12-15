namespace Server;

public sealed class ApiService(HttpClient httpClient, WeatherCache cache, BrightSkyFetchGate fetchGate,
    IOptions<BrightSkyOptions> options, ILogger<ApiService> logger, WeatherClientRequestBudget clientBudget)
{
    private readonly BrightSkyOptions _options = options.Value;

    public Task<WeatherResponseModel?> GetCurrentWeatherData(string latitude, string longitude,
        CancellationToken cancellationToken = default)
    {
        var (lat, lon) = NormalizeCoordinates(latitude, longitude);
        return cache.GetOrCreateAsync($"current:{lat}:{lon}", TimeSpan.FromMinutes(_options.CurrentWeatherCacheMinutes),
            async token => await FetchAsync<WeatherResponseModel>("current_weather", Coordinates(lat, lon), token) ?? new(),
            response => 1 + response.Sources.Length, cancellationToken,
            cacheDuration: response => response.Weather is null ? TimeSpan.FromSeconds(_options.NegativeCacheSeconds) : TimeSpan.FromMinutes(_options.CurrentWeatherCacheMinutes));
    }

    // Only current conditions and the small station list are cached here. WeatherService caches processed ranges.
    public Task<WeatherSeries<DailyWeatherSummary>?> GetDailyWeatherData(DateTime start, DateTime endExclusive,
        string latitude, string longitude, CancellationToken cancellationToken = default)
    {
        var (lat, lon) = NormalizeCoordinates(latitude, longitude);
        var query = Coordinates(lat, lon);
        query["date"] = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        query["last_date"] = endExclusive.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return FetchAsync<WeatherSeries<DailyWeatherSummary>>("weather", query, cancellationToken, async (content, token) =>
        {
            await using var stream = await content.ReadAsStreamAsync(token);
            return await WeatherRangeReader.ReadAsync(stream, start, endExclusive, token);
        });
    }

    public async Task<IReadOnlyList<WeatherStationOption>> GetStationOptionsAsync(CancellationToken cancellationToken = default) =>
        await cache.GetOrCreateAsync<IReadOnlyList<WeatherStationOption>>("stations:picker", TimeSpan.FromHours(_options.StationCacheHours), async token =>
        {
            var response = await FetchAsync<MultipleWeatherResponseModel>("sources", new Dictionary<string, string?>
            {
                ["lat"] = _options.StationSearchLatitude.ToString(CultureInfo.InvariantCulture),
                ["lon"] = _options.StationSearchLongitude.ToString(CultureInfo.InvariantCulture),
                ["max_dist"] = _options.StationSearchRadiusMetres.ToString(CultureInfo.InvariantCulture)
            }, token);
            return (response?.Sources ?? []).Where(station => !string.IsNullOrWhiteSpace(station.StationId) &&
                    string.Equals(station.ObservationType, "synop", StringComparison.OrdinalIgnoreCase) &&
                    station.Latitude is >= -90 and <= 90 && station.Longitude is >= -180 and <= 180)
                .Select(station => new WeatherStationOption
                {
                    Id = station.StationId!, Text = WeatherDashboardService.NormalizeStationName(station.StationName),
                    Latitude = station.Latitude!.Value, Longitude = station.Longitude!.Value
                }).DistinctBy(station => station.Id)
                .OrderBy(station => station.Text, StringComparer.Create(WeatherTime.Culture, false)).ToArray();
        }, stations => 1 + stations.Count, cancellationToken,
            cacheDuration: stations => stations.Count == 0 ? TimeSpan.FromSeconds(_options.NegativeCacheSeconds) : TimeSpan.FromHours(_options.StationCacheHours)) ?? [];

    private static Dictionary<string, string?> Coordinates(string lat, string lon) => new()
    {
        ["lat"] = lat, ["lon"] = lon, ["tz"] = WeatherTime.ZoneId
    };

    public static (string Latitude, string Longitude) NormalizeCoordinates(string latitude, string longitude)
    {
        if (NormalizeLatitude(latitude) is not { } lat || NormalizeLongitude(longitude) is not { } lon)
            throw new ArgumentException("Latitude must be -90 to 90 and longitude -180 to 180.");
        return (lat, lon);
    }

    internal static string? NormalizeLatitude(string value) => NormalizeCoordinate(value, 90);
    internal static string? NormalizeLongitude(string value) => NormalizeCoordinate(value, 180);

    private static string? NormalizeCoordinate(string value, double limit) =>
        double.TryParse(value.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && Math.Abs(number) <= limit ? number.ToString("0.00", CultureInfo.InvariantCulture) : null;

    private async Task<T?> FetchAsync<T>(string path, Dictionary<string, string?> query, CancellationToken token,
        Func<HttpContent, CancellationToken, Task<T?>>? read = null)
    {
        var uri = QueryHelpers.AddQueryString(path, query);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(_options.RequestTimeoutSeconds));
            using var lease = await fetchGate.Limiter.AcquireAsync(1, timeout.Token);
            if (!lease.IsAcquired) throw new WeatherRequestLimitException("The weather service is busy. Try Refresh again in a minute.");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Options.Set(WeatherClientRequestBudget.RequestKey, clientBudget);
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();
            return read is null ? await response.Content.ReadFromJsonAsync<T>(timeout.Token) : await read(response.Content, timeout.Token);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is System.Net.HttpStatusCode.NotFound)
        {
            logger.LogInformation("No Bright Sky observations for endpoint {Endpoint}", path);
            return default;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !token.IsCancellationRequested)
        {
            logger.LogWarning("Bright Sky endpoint {Endpoint} failed ({ErrorType}, HTTP {StatusCode})", path,
                exception.GetType().Name, (exception as HttpRequestException)?.StatusCode);
            throw;
        }
    }
}
