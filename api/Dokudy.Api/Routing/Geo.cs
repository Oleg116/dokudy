namespace Dokudy.Api.Routing;

public static class Geo
{
    private const double EarthRadiusKm = 6371;

    public static double DistanceKm(double latA, double lonA, double latB, double lonB)
    {
        var dLat = double.DegreesToRadians(latB - latA);
        var dLon = double.DegreesToRadians(lonB - lonA);
        var h = Math.Pow(Math.Sin(dLat / 2), 2)
            + Math.Cos(double.DegreesToRadians(latA)) * Math.Cos(double.DegreesToRadians(latB)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Sqrt(h));
    }
}
