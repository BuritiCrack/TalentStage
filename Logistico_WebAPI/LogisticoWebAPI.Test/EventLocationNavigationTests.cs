using System.Globalization;
using LogisticoWebAPI.Frontend.Helpers;

namespace LogisticoWebAPI.Test;

[TestClass]
public class EventLocationNavigationTests
{
    [DataTestMethod]
    [DataRow("es-CO")]
    [DataRow("fr-FR")]
    [DataRow("en-US")]
    public void DestinationUsesInvariantConfirmedCoordinatesWithoutOrigin(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.AreEqual("https://www.google.com/maps/dir/?api=1&destination=4.60971%2C-74.08175",
                EventLocationNavigation.Url(4.60971, -74.08175));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [DataTestMethod]
    [DataRow(0d, 0d, "0%2C0")]
    [DataRow(-90d, -180d, "-90%2C-180")]
    [DataRow(90d, 180d, "90%2C180")]
    public void ZeroAndBoundaryDestinationsAreValid(double latitude, double longitude, string destination)
        => Assert.AreEqual("https://www.google.com/maps/dir/?api=1&destination=" + destination,
            EventLocationNavigation.Url(latitude, longitude));

    [TestMethod]
    public void MissingInvalidAndNonfinitePairsHaveNoNavigation()
    {
        foreach (var pair in new (double?, double?)[] { (null, null), (1, null), (null, 1),
            (91, 0), (-91, 0), (0, 181), (0, -181), (double.NaN, 0), (0, double.PositiveInfinity), (double.NegativeInfinity, 0) })
            Assert.IsNull(EventLocationNavigation.Url(pair.Item1, pair.Item2));
    }
}
