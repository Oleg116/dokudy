using System.Text.Json;

namespace Dokudy.Api.Catalog;

/// <summary>A city. Without a <see cref="Destination"/> it can only be a starting point.</summary>
/// <param name="Country">ISO 3166 country code, e.g. UA.</param>
/// <param name="OriginAllowed">Whether a trip can start here.</param>
/// <param name="Hub">Main station routes start and end at. Defaults to the city centre.</param>
public sealed record City(
    string Slug, string Name, string Country, double Latitude, double Longitude,
    DestinationInfo? Destination = null, bool OriginAllowed = true, GeoPoint? Hub = null)
{
    public GeoPoint RoutePoint => Hub ?? new GeoPoint(Latitude, Longitude);
}

public sealed record GeoPoint(double Latitude, double Longitude);

/// <param name="BookingQuery">City name to search for on Booking.</param>
/// <param name="DailyPerPerson">Estimate: food and local transport per person per day, UAH.</param>
/// <param name="SearchRadius">Accommodation search radius from the city centre, metres.</param>
public sealed record DestinationInfo(string BookingQuery, decimal DailyPerPerson, int SearchRadius);

/// <summary>Ticket and border estimates, used until there is a source for them.</summary>
/// <param name="BorderCrossings">Crossings used by scheduled buses.</param>
public sealed record TransportEstimates(
    FareEstimates Fares, BorderDelays BorderDelays, IReadOnlyList<CrossingPoint> BorderCrossings);

/// <param name="ExitId">Nakordoni checkpoint ID for leaving Ukraine.</param>
/// <param name="EntryId">Nakordoni checkpoint ID for entering Ukraine.</param>
public sealed record CrossingPoint(string Name, double Latitude, double Longitude, string ExitId, string EntryId);

public sealed record FareEstimates(
    FareRate LocalUkraine, FareRate LocalAbroad, FareRate DomesticUkraine, FareRate DomesticAbroad, FareRate CrossBorder);

/// <summary>Ticket price per person, UAH: Base + kilometres × PerKm.</summary>
public sealed record FareRate(decimal Base, decimal PerKm);

public sealed record BorderDelays(BorderDelay Bus, BorderDelay Train);

/// <summary>Time lost at the border on top of the timetable.</summary>
/// <param name="Statistics">Where the numbers come from; null for our own estimate.</param>
public sealed record BorderDelay(int LikelyMinutes, int WorstMinutes, BorderStatistics? Statistics = null);

/// <param name="ValidUntil">Nakordoni data may not be kept longer than 24 hours.</param>
public sealed record BorderStatistics(string Crossing, DateTimeOffset UpdatedAt, DateTimeOffset ValidUntil);

public sealed record CityCatalog(DateOnly UpdatedAt, TransportEstimates Transport, IReadOnlyList<City> Cities)
{
    public City? Find(string slug) =>
        Cities.FirstOrDefault(c => string.Equals(c.Slug, slug, StringComparison.OrdinalIgnoreCase));

    public static CityCatalog Load(string path)
    {
        using var stream = File.OpenRead(path);
        var catalog = JsonSerializer.Deserialize<CityCatalog>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException($"City catalog is empty: {path}");

        if (catalog.Cities.DistinctBy(c => c.Slug).Count() != catalog.Cities.Count)
            throw new InvalidDataException("City catalog contains a duplicate slug.");

        return catalog;
    }
}
