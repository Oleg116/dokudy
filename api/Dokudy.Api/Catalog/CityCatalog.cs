using System.Text.Json;

namespace Dokudy.Api.Catalog;

/// <summary>A city. Without a <see cref="Destination"/> it can only be a starting point.</summary>
/// <param name="Country">ISO 3166 country code, e.g. UA.</param>
/// <param name="OriginAllowed">Whether a trip can start here.</param>
public sealed record City(
    string Slug, string Name, string Country, double Latitude, double Longitude,
    DestinationInfo? Destination = null, bool OriginAllowed = true);

/// <param name="BookingQuery">City name to search for on Booking.</param>
/// <param name="DailyPerPerson">Estimate: food and local transport per person per day, UAH.</param>
/// <param name="TransferPerPerson">Estimate: one-way surcharge (mountain transfer, border crossing), UAH.</param>
/// <param name="SearchRadius">Accommodation search radius from the city centre, metres.</param>
public sealed record DestinationInfo(string BookingQuery, decimal DailyPerPerson, decimal TransferPerPerson, int SearchRadius);

/// <summary>One-way fare estimate: BaseFare + road kilometres × FarePerKm.</summary>
public sealed record TransportRates(decimal BaseFare, decimal FarePerKm, double RoadFactor);

public sealed record CityCatalog(DateOnly UpdatedAt, TransportRates Transport, IReadOnlyList<City> Cities)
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
