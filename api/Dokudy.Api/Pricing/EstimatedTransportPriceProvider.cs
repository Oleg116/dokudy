using Dokudy.Api.Catalog;

namespace Dokudy.Api.Pricing;

/// <summary>Estimates fares from the distance between cities. A rough stand-in until there is a ticket source.</summary>
public sealed class EstimatedTransportPriceProvider(CityCatalog catalog) : ITransportPriceProvider
{
    public TransportQuote GetRoundTrip(City origin, City destination, int people)
    {
        var rates = catalog.Transport;
        var roadKm = (decimal)(DistanceKm(origin, destination) * rates.RoadFactor);
        var oneWay = rates.BaseFare + roadKm * rates.FarePerKm + (destination.Destination?.TransferPerPerson ?? 0);
        return new(oneWay * 2 * people, PriceType.Estimate, catalog.UpdatedAt);
    }

    private static double DistanceKm(City a, City b)
    {
        const double earthRadiusKm = 6371;
        var dLat = double.DegreesToRadians(b.Latitude - a.Latitude);
        var dLon = double.DegreesToRadians(b.Longitude - a.Longitude);
        var h = Math.Pow(Math.Sin(dLat / 2), 2)
            + Math.Cos(double.DegreesToRadians(a.Latitude)) * Math.Cos(double.DegreesToRadians(b.Latitude))
            * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * earthRadiusKm * Math.Asin(Math.Sqrt(h));
    }
}
