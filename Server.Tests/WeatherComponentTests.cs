using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Server.Components.Pages;
using Syncfusion.Blazor;
using Syncfusion.Blazor.Charts;

namespace Server.Tests;

[Collection(nameof(SyncfusionComponentCollection))]
public sealed class WeatherComponentTests
{
    [Fact]
    public void HistoricalSamples_ShowEachMeasuresActualContribution()
    {
        using var context = new BunitContext();
        var data = WeatherDashboardService.CreateHistoricalAverages([
            new(new(2023, 10, 1), 20, 10, 15, 1, 2) { SunshineObservations = 23 },
            new(new(2024, 10, 1), 20, 10, 15, 1, 3)]);
        var component = context.Render<HistoricalAverages>(parameters => parameters.Add(p => p.Data, data));
        Assert.Contains("complete sunshine days: 1/2", component.Markup);
        Assert.Contains("complete rain days: 2/2", component.Markup);
        Assert.Contains("Temperature: 2/2", component.Markup);
    }
    [Fact]
    public async Task ClimateMonthPicker_StartsAtTheRequestedMonthAndRetainsUserSelection()
    {
        using var context = new BunitContext();
        var matrix = new double?[13, 9]; matrix[9, 6] = 15;
        var component = context.Render<HeatMap>(parameters => parameters.Add(p => p.HeatMapData, matrix).Add(p => p.InitialMonth, 9));
        Assert.StartsWith("15.0", component.Find(".climate-month-measures dd").TextContent);
        await component.Find("#climate-month").ChangeAsync(new() { Value = "12" });
        component.Render(parameters => parameters.Add(p => p.HeatMapData, matrix).Add(p => p.InitialMonth, 9));
        Assert.Contains("Annual totals", component.Find(".climate-month-measures").TextContent);
    }
    [Fact]
    public void MissingCurrentMeasurements_ShowNaWithoutUnits()
    {
        using var context = new BunitContext();
        var component = context.Render<CurrentWeather>(parameters => parameters.Add(p => p.CurrentWeatherData,
            new WeatherResponseModel { Weather = new() }));
        Assert.Equal("n/a", component.Find(".temp-value").TextContent);
        Assert.All(component.FindAll("dd"), element => Assert.Equal("n/a", element.TextContent));
    }

    [Fact]
    public void ClimateCoverage_ExposesSamplesAndWarnsAboutIncompleteObservations()
    {
        using var context = new BunitContext();
        var month = new ClimateMonthSummary(7, null, null, null, null, null, null, null, null, null, 1)
        { ExpectedYears = 5, CompleteSunshineYears = 1, SunshineCoverage = 0.2 };
        var component = context.Render<ObservationCoverage>(parameters => parameters.Add(p => p.Months, new[] { month }));
        Assert.Contains("Some observations are missing", component.Find("[role=status]").TextContent);
        Assert.Contains("1/5", component.Find("tbody").TextContent);
        Assert.Contains("20.0", component.Find("tbody").TextContent);
        Assert.Contains("0/5", component.Find("tbody").TextContent);
        Assert.Contains("Before 2024", component.Markup);
        Assert.Contains("May–July", component.Markup);
    }
    [Fact]
    public void CurrentWeather_DistinguishesLoadingEmptyAndFailure()
    {
        using var context = new BunitContext();
        var component = context.Render<CurrentWeather>(parameters => parameters.Add(p => p.IsLoading, true));
        Assert.Contains("Loading current conditions", component.Markup);
        component.Render(parameters => parameters.Add(p => p.IsLoading, false));
        Assert.DoesNotContain("Loading", component.Markup); Assert.Contains("No current observations", component.Markup);
        component.Render(parameters => parameters.Add(p => p.ErrorMessage, "Unable to load current conditions. Try Refresh again."));
        Assert.Contains("Try Refresh again", component.Find("[role=status]").TextContent);
    }
    [Fact]
    public void RainCondition_ShowsExistingRainAsset()
    {
        using var context = new BunitContext();
        var component = context.Render<CurrentWeather>(parameters => parameters.Add(p => p.CurrentWeatherData,
            new WeatherResponseModel { Weather = new() { Icon = "rain", Temperature = 12.5 } }));
        Assert.Equal("/images/rainy.png", component.Find("img").GetAttribute("src"));
        Assert.Contains("12.5", component.Markup); Assert.DoesNotContain("Last updated", component.Markup);
    }
    [Fact]
    public void EmptyHistoricalData_DoesNotRenderZeroOrRecordYear()
    {
        using var context = new BunitContext();
        var component = context.Render<HistoricalAverages>();
        Assert.Contains("No historical observations", component.Markup); Assert.DoesNotContain("0.0", component.Markup);
        Assert.Empty(component.FindAll(".metric-value"));
    }
    [Fact]
    public void HeatMap_UsesSemanticHeadersAndPreservesMissingValues()
    {
        using var context = new BunitContext();
        var matrix = new double?[13, 9]; matrix[0, 8] = 0;
        var component = context.Render<HeatMap>(parameters => parameters.Add(p => p.HeatMapData, matrix));
        Assert.Equal("0.0", component.Find("tr[data-measure='8'] td").TextContent);
        Assert.Equal("n/a", component.FindAll("tr[data-measure='8'] td")[1].TextContent);
        Assert.Equal(14, component.FindAll("th[scope=col]").Count); Assert.Equal(9, component.FindAll("th[scope=row]").Count);
    }
    [Fact]
    public async Task ClimateMonthPicker_PreservesZeroMissingAndAnnualValues()
    {
        using var context = new BunitContext();
        var matrix = new double?[13, 9];
        matrix[0, 6] = 0;
        matrix[11, 6] = -3.5;
        matrix[12, 2] = 1906.1;
        var component = context.Render<HeatMap>(parameters => parameters.Add(p => p.HeatMapData, matrix));
        Assert.Equal(13, component.FindAll("#climate-month option").Count);
        Assert.Equal(9, component.FindAll(".climate-month-measures dd").Count);
        Assert.StartsWith("0.0", component.Find(".climate-month-measures dd").TextContent);
        await component.Find("#climate-month").ChangeAsync(new() { Value = "11" });
        Assert.StartsWith("-3.5", component.Find(".climate-month-measures dd").TextContent);
        await component.Find("#climate-month").ChangeAsync(new() { Value = "12" });
        Assert.StartsWith("n/a", component.Find(".climate-month-measures dd").TextContent);
        Assert.Contains("1906.1", component.FindAll(".climate-month-measures dd")[7].TextContent);
        Assert.Contains("Annual totals", component.Find(".climate-month-measures").TextContent);
        Assert.Contains("var(--summary-bg)", component.Find("tr[data-measure='2'] td.annual-summary").GetAttribute("style"));
    }
    [Fact]
    public async Task ClimateComparison_CanBeOpenedAndClosedWithNamedControl()
    {
        using var context = new BunitContext();
        var component = context.Render<HeatMap>();
        var button = component.Find(".climate-compare");
        Assert.Equal("false", button.GetAttribute("aria-expanded")?.ToLowerInvariant());
        await button.ClickAsync(new());
        Assert.Equal("true", component.Find(".climate-compare").GetAttribute("aria-expanded")?.ToLowerInvariant());
        Assert.Single(component.FindAll(".climate-matrix.is-expanded"));
        await component.Find(".climate-compare").ClickAsync(new());
        Assert.Empty(component.FindAll(".climate-matrix.is-expanded"));
    }
    [Fact]
    public async Task ChartSeriesButtons_ExposeAndToggleTheActualSeriesState()
    {
        using var context = new BunitContext();
        context.Services.AddSyncfusionBlazor();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Renderer.SetRendererInfo(new RendererInfo("Server", true));
        var component = context.Render<WeatherChart>(parameters => parameters.Add(p => p.Temperatures,
            new[] { new ChartDataModel { X = "1", High = 12, Mean = 8, Low = 4, Precipitation = null } }));
        Assert.Equal(4, component.FindAll(".chart-key[aria-pressed='true']").Count);
        await component.Find("button[aria-label='Daily mean']").ClickAsync(new());
        Assert.Equal("false", component.Find("button[aria-label='Daily mean']").GetAttribute("aria-pressed"));
        Assert.False(component.FindComponents<ChartSeries>().Single(series => series.Instance.YName == "Mean").Instance.Visible);
        await component.Find("button[aria-label='Daily mean']").ClickAsync(new());
        Assert.True(component.FindComponents<ChartSeries>().Single(series => series.Instance.YName == "Mean").Instance.Visible);
        Assert.Equal("n/a", component.Find(".daily-values-table tbody td:last-child").TextContent);
        Assert.Empty(component.FindAll(".daily-values-table .annual-summary"));
    }

    [Fact]
    public async Task ChartInteropFailure_PreservesValuesAndOffersLocalRecovery()
    {
        using var context = new BunitContext();
        context.Services.AddSyncfusionBlazor();
        context.Services.AddSingleton<IErrorBoundaryLogger, SilentBoundaryLogger>();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var failCharts = true;
        context.ComponentFactories.Add<SfChart>(() => failCharts ? new FailingChart() : new SfChart());
        context.Renderer.SetRendererInfo(new RendererInfo("Server", true));
        var component = context.Render<WeatherChart>(parameters => parameters.Add(p => p.Temperatures,
            new[] { new ChartDataModel { X = "1", High = 12, Mean = 8, Low = 4, Precipitation = 2 } }));
        component.WaitForAssertion(() => Assert.Contains("The values remain available in the table below", component.Markup));
        Assert.Equal("12.0", component.Find(".daily-values-table tbody td").TextContent);
        Assert.Equal(4, component.FindAll(".chart-key").Count);
        Assert.NotEmpty(component.FindAll(".plot-retry"));
        failCharts = false;
        await component.Find(".plot-retry").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Single(component.FindAll(".plot-retry")));
        Assert.Equal("temperature-chart", Assert.Single(component.FindComponents<SfChart>()).Instance.ID);
    }

    private sealed class SilentBoundaryLogger : IErrorBoundaryLogger
    {
        public ValueTask LogErrorAsync(Exception exception) => ValueTask.CompletedTask;
    }

    private sealed class FailingChart : SfChart
    {
        protected override Task OnAfterRenderAsync(bool firstRender) =>
            throw new Microsoft.JSInterop.JSException("Unexpected token ',' in tooltip JSON");
    }
}
