namespace Server.Tests;

public sealed class ObservationCoverageTests
{
    [Fact]
    public void RainAndSunshine_ArePreservedOnDaysWithoutTemperature()
    {
        var days = WeatherService.CreateDayModels([
            new WeatherModel { TimeStamp = new(2025, 7, 1, 12, 0, 0, TimeSpan.FromHours(2)), Precipitation = 20, SunshineHours = 60 },
            new WeatherModel { TimeStamp = new(2025, 7, 2, 12, 0, 0, TimeSpan.FromHours(2)), Temperature = 20, Precipitation = 1, SunshineHours = 60 }
        ]);
        Assert.Equal(2, days.Count);
        Assert.Null(days[0].MeanTemp);
        Assert.Equal(21, days.Sum(day => day.Precipitation));
        Assert.Equal(2, days.Sum(day => day.SunshineHours));
    }

    [Fact]
    public void SparseMonths_CannotProduceApparentlyCompleteAnnualTotals()
    {
        var days = Enumerable.Range(1, 12).Select(month => new DailyWeatherSummary(new(2025, month, 1), 20, 20, 20, 1, 1));
        var months = WeatherService.BuildClimateChartData(days);
        Assert.All(months, month => { Assert.Null(month.Precipitation); Assert.Null(month.SunshineHours); });
        var matrix = WeatherDashboardService.CreateHeatMapData(months);
        Assert.Null(matrix[12, 1]);
        Assert.Null(matrix[12, 2]);
    }

    [Theory]
    [InlineData(2025, 3, 30, 23)]
    [InlineData(2025, 10, 26, 25)]
    public void CompleteAccumulations_RespectBerlinClockChangeDays(int year, int month, int day, int expectedHours)
    {
        var start = new DateTime(year, month, day);
        var utc = TimeZoneInfo.ConvertTimeToUtc(start, WeatherTime.Zone);
        var rows = Enumerable.Range(1, expectedHours).Select(hour => new WeatherModel
        { TimeStamp = new DateTimeOffset(utc.AddHours(hour)), Precipitation = 1, SunshineHours = 60 });
        var summary = Assert.Single(WeatherService.CreateDayModels(rows, start, start.AddDays(1)));
        Assert.Equal(expectedHours, summary.ExpectedIntervals);
        Assert.True(summary.CompletePrecipitation);
        Assert.True(summary.CompleteSunshine);
        Assert.Equal(expectedHours, summary.Precipitation);
        Assert.Equal(expectedHours, summary.SunshineHours);
        Assert.Null(summary.MeanTemp);
    }

    [Fact]
    public void FullRainMonth_RemainsValidWithoutAnyTemperature()
    {
        var days = Enumerable.Range(1, 31).Select(day => new DailyWeatherSummary(new(2025, 7, day), null, null, null, 1, 1));
        var month = Assert.Single(WeatherService.BuildClimateChartData(days, [2024, 2025]));
        Assert.Equal(31, month.Precipitation);
        Assert.Equal(31, month.SunshineHours);
        Assert.Null(month.RecordHigh);
        Assert.Null(month.MeanTemp);
        Assert.Equal(1, month.SampleCount);
        Assert.Equal(2, month.ExpectedYears);
        Assert.Equal(1, month.CompletePrecipitationYears);
        Assert.Equal(0.5, month.PrecipitationCoverage);
        Assert.Equal(0, month.TemperatureCoverage);
    }

    [Fact]
    public void ASingleMissingRainInterval_InvalidatesOnlyTheRainTotal()
    {
        var days = Enumerable.Range(1, 31).Select(day => new DailyWeatherSummary(new(2025, 7, day), 20, 10, 15, 1, 1)
        { PrecipitationObservations = day == 5 ? 23 : 24 });
        var month = Assert.Single(WeatherService.BuildClimateChartData(days));
        Assert.Null(month.Precipitation);
        Assert.Equal(31, month.SunshineHours);
        Assert.Equal(0, month.CompletePrecipitationYears);
        Assert.Equal(1, month.CompleteSunshineYears);
        Assert.True(month.PrecipitationCoverage < 1);
    }

    [Fact]
    public void CompleteYear_ProducesAnnualTotalsAndFullCoverage()
    {
        var days = Enumerable.Range(0, 365).Select(offset => new DailyWeatherSummary(new DateTime(2025, 1, 1).AddDays(offset), 20, 10, 15, 1, 2));
        var months = WeatherService.BuildClimateChartData(days);
        var matrix = WeatherDashboardService.CreateHeatMapData(months);
        Assert.Equal(365, matrix[12, 1]);
        Assert.Equal(730, matrix[12, 2]);
        Assert.All(months, month => Assert.False(month.IsIncomplete));
    }
}
