namespace Server.Tests;

public sealed class SolarPositionTests
{
    [Theory]
    [InlineData(3, true)]
    [InlineData(7, false)]
    [InlineData(12, false)]
    [InlineData(22, true)]
    public void HorizonCrossingHours_AreNotInferredAsZero(int hour, bool night) =>
        Assert.Equal(night, SolarPosition.IsEntireIntervalNight(new(2023, 10, 1, hour, 0, 0, TimeSpan.FromHours(2)),
            new Source { Latitude = 51.0249, Longitude = 13.775 }));

    [Fact]
    public void SolarPosition_DoesNotDependOnTheTimestampOffset()
    {
        var utc = new DateTimeOffset(2023, 10, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(SolarPosition.Altitude(utc, 51, 13), SolarPosition.Altitude(utc.ToOffset(TimeSpan.FromHours(2)), 51, 13));
    }
}
