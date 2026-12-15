using Syncfusion.Blazor.DropDowns;

namespace Server.Components.Pages;

public partial class Index : IAsyncDisposable
{
    [Inject] private WeatherDashboardService DashboardService { get; set; } = null!;
    [Inject] private WeatherService WeatherService { get; set; } = null!;
    [Inject] private IJSRuntime Js { get; set; } = null!;
    [Inject] private ILogger<Index> Logger { get; set; } = null!;
    [Inject] private TimeProvider TimeProvider { get; set; } = null!;
    [Inject] private IOptions<BrightSkyOptions> Options { get; set; } = null!;
    private WeatherDashboardPageState State { get; } = new();
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _loadCancellation;
    private CancellationTokenSource? _locationCancellation;
    private long _activeLoadVersion;
    private long _locationVersion;
    private string TodayLabel => WeatherDashboardPageState.FormatDayLabel(GetToday());
    private bool IsLeapDay => GetToday() is { Month: 2, Day: 29 };
    private bool CanGoPrevious => State.SelectedMonth > new DateTime(Options.Value.EarliestYear, 1, 1);
    private static readonly Dictionary<string, object> StationInputAttributes = new() { ["aria-label"] = "Station" };

    protected override void OnInitialized()
    {
        State.Initialize(GetToday(), Options.Value);
        State.IsRefreshing = true;
        State.IsStationsLoading = true;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Prerender the full shell immediately; only the interactive instance performs network loads.
        if (!firstRender) return;
        await Task.WhenAll(LoadStationList(), RefreshData());
        if (!_lifetime.IsCancellationRequested) await InvokeAsync(StateHasChanged);
    }

    private async Task LoadStationList()
    {
        try
        {
            State.SetStationOptions(await DashboardService.GetStationOptionsAsync(_lifetime.Token));
            State.StationErrorMessage = State.StationData.Count == 0 ? WeatherDashboardPageState.StationsUnavailableMessage : null;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            Logger.LogWarning(exception, "Unable to load stations");
            State.StationErrorMessage = WeatherDashboardPageState.StationsUnavailableMessage;
        }
        finally
        {
            State.IsStationsLoading = false;
            if (!_lifetime.IsCancellationRequested) await InvokeAsync(StateHasChanged);
        }
    }

    private async Task RefreshData()
    {
        CancelLocationLookup();
        if (!State.TryNormalizeCoordinates(out var latitude, out var longitude))
        {
            State.SetError(WeatherDashboardPageState.InvalidCoordinatesMessage);
            State.IsRefreshing = false;
            return;
        }
        var month = new DateTime(GetToday().Year, GetToday().Month, 1);
        State.ApplyNormalizedCoordinates(latitude, longitude);
        State.PrepareForDashboardLoad();
        var (version, token) = BeginLoad();
        State.IsRefreshing = true;
        await InvokeAsync(StateHasChanged);
        try
        {
            var snapshot = await DashboardService.GetDashboardAsync(latitude, longitude, month, token,
                (partial, section) => InvokeAsync(() =>
                {
                    if (!IsCurrentLoad(version)) return;
                    State.SetSelectedMonth(month);
                    State.ApplySnapshot(partial, latitude, longitude);
                    State.MarkSectionLoaded(section);
                    StateHasChanged();
                }));
            if (!IsCurrentLoad(version)) return;
            State.SetSelectedMonth(month);
            State.ApplySnapshot(snapshot, latitude, longitude);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (IsCurrentLoad(version))
            {
                Logger.LogError(exception, "Unable to load dashboard");
                State.SetError(exception is WeatherRequestLimitException ? exception.Message : WeatherDashboardPageState.DashboardLoadFailedMessage);
            }
        }
        finally
        {
            if (IsCurrentLoad(version)) { State.IsRefreshing = false; State.FinishDashboardLoad(); await InvokeAsync(StateHasChanged); }
        }
    }

    private void OnCoordinatesEdited()
    {
        CancelLocationLookup();
        if (State.ErrorMessage == WeatherDashboardPageState.InvalidCoordinatesMessage && State.TryNormalizeCoordinates(out _, out _))
            State.SetError(null);
    }

    private async Task OnChange(ChangeEventArgs<string, WeatherStationOption> args)
    {
        if (args.ItemData is null || !args.IsInteracted || State.IsBusy) return;
        CancelLocationLookup();
        State.SetStationCoordinates(args.ItemData);
        await RefreshData();
    }

    private async Task ChangeMonth(int offset)
    {
        if (State.IsBusy || State.LoadedLatitude is null || State.LoadedLongitude is null) return;
        CancelLocationLookup();
        var month = State.SelectedMonth.AddMonths(offset);
        if (month > GetToday() || month.Year < Options.Value.EarliestYear) return;
        var (version, token) = BeginLoad();
        State.IsMonthNavigationLoading = true;
        State.SetChartError(null);
        await InvokeAsync(StateHasChanged);
        try
        {
            var data = await DashboardService.GetMonthlyChartAsync(State.LoadedLatitude, State.LoadedLongitude, month, token);
            if (IsCurrentLoad(version)) State.SetMonthlyChart(data, month, WeatherService.ChartPeriod(month));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (IsCurrentLoad(version))
            {
                Logger.LogWarning(exception, "Unable to change month");
                State.SetChartError(exception is WeatherRequestLimitException ? exception.Message : WeatherDashboardPageState.ChartLoadFailedMessage);
            }
        }
        finally
        {
            if (IsCurrentLoad(version)) { State.IsMonthNavigationLoading = false; await InvokeAsync(StateHasChanged); }
        }
    }

    private async Task UseCurrentLocation()
    {
        CancelLocationLookup();
        var version = _locationVersion;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        cancellation.CancelAfter(TimeSpan.FromSeconds(15));
        _locationCancellation = cancellation;
        State.IsLocating = true;
        State.SetError(null);
        try
        {
            var position = await Js.InvokeAsync<BrowserLocation>("weatherDashboardLocation.get", cancellation.Token);
            if (!IsCurrentLocation(version) || cancellation.IsCancellationRequested) return;
            if (position.Error is not null) { State.SetError(position.Error); return; }
            State.ApplyNormalizedCoordinates(position.Latitude.ToString(CultureInfo.InvariantCulture), position.Longitude.ToString(CultureInfo.InvariantCulture));
            await RefreshData();
        }
        catch (OperationCanceledException)
        {
            if (IsCurrentLocation(version)) State.SetError("Location lookup timed out. Enter coordinates or choose a station.");
        }
        catch (JSException)
        {
            if (IsCurrentLocation(version)) State.SetError("Location is unavailable. Enter coordinates or choose a station.");
        }
        finally
        {
            if (version == _locationVersion) { State.IsLocating = false; _locationCancellation = null; }
        }
    }

    private bool IsCurrentLocation(long version) => !_lifetime.IsCancellationRequested && version == _locationVersion;
    private void CancelLocationLookup()
    {
        _locationVersion++;
        _locationCancellation?.Cancel();
        _locationCancellation = null;
        State.IsLocating = false;
    }

    private (long, CancellationToken) BeginLoad()
    {
        var version = Interlocked.Increment(ref _activeLoadVersion);
        _loadCancellation?.Cancel();
        _loadCancellation?.Dispose();
        _loadCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        return (version, _loadCancellation.Token);
    }
    private bool IsCurrentLoad(long version) => !_lifetime.IsCancellationRequested && version == Volatile.Read(ref _activeLoadVersion);
    private DateTime GetToday() => WeatherTime.Today(TimeProvider);
    public ValueTask DisposeAsync()
    {
        CancelLocationLookup();
        _lifetime.Cancel();
        _loadCancellation?.Dispose();
        _lifetime.Dispose();
        return ValueTask.CompletedTask;
    }
    public sealed record BrowserLocation(double Latitude, double Longitude, string? Error);
}
