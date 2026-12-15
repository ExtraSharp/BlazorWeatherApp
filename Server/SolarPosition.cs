namespace Server;

internal static class SolarPosition
{
    // NOAA solar-position approximation, evaluated in UTC:
    // https://gml.noaa.gov/grad/solcalc/solareqns.PDF
    internal static bool IsEntireIntervalNight(DateTimeOffset end, Source? source)
    {
        if (source?.Latitude is not { } latitude || source.Longitude is not { } longitude ||
            !double.IsFinite(latitude) || !double.IsFinite(longitude) || latitude is < -90 or > 90 || longitude is < -180 or > 180)
            return false;
        // Sunrise uses -0.833 degrees. The -3 degree margin and ten-minute samples
        // conservatively exclude horizon crossings and approximation error throughout the hour.
        for (var minutes = 0; minutes <= 60; minutes += 10)
            if (Altitude(end.ToUniversalTime().AddMinutes(-minutes), latitude, longitude) > -3) return false;
        return true;
    }

    internal static double Altitude(DateTimeOffset utc, double latitude, double longitude)
    {
        utc = utc.ToUniversalTime();
        var radians = Math.PI / 180;
        var gamma = 2 * Math.PI / (DateTime.IsLeapYear(utc.Year) ? 366 : 365) *
            (utc.DayOfYear - 1 + (utc.TimeOfDay.TotalHours - 12) / 24);
        var equation = 229.18 * (0.000075 + 0.001868 * Math.Cos(gamma) - 0.032077 * Math.Sin(gamma) -
            0.014615 * Math.Cos(2 * gamma) - 0.040849 * Math.Sin(2 * gamma));
        var declination = 0.006918 - 0.399912 * Math.Cos(gamma) + 0.070257 * Math.Sin(gamma) -
            0.006758 * Math.Cos(2 * gamma) + 0.000907 * Math.Sin(2 * gamma) -
            0.002697 * Math.Cos(3 * gamma) + 0.00148 * Math.Sin(3 * gamma);
        var hourAngle = (utc.TimeOfDay.TotalMinutes + equation + 4 * longitude) / 4 - 180;
        var cosine = Math.Sin(latitude * radians) * Math.Sin(declination) +
            Math.Cos(latitude * radians) * Math.Cos(declination) * Math.Cos(hourAngle * radians);
        return 90 - Math.Acos(Math.Clamp(cosine, -1, 1)) / radians;
    }
}
