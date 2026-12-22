using System.Globalization;

namespace LogisticoWebAPI.Frontend.Helpers;

public static class EventLocationNavigation
{
    public static string? Url(double? latitude, double? longitude)
    {
        if (latitude is not double lat || longitude is not double lon ||
            !double.IsFinite(lat) || !double.IsFinite(lon) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180)
            return null;
        return "https://www.google.com/maps/dir/?api=1&destination=" +
            lat.ToString("R", CultureInfo.InvariantCulture) + "%2C" + lon.ToString("R", CultureInfo.InvariantCulture);
    }
}

public readonly record struct EventLocationPoint(double? Latitude, double? Longitude);
