using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;
using Dokudy.Api.Routing;

namespace Dokudy.Api.Trips;

/// <summary>
/// Narrows the catalog down to the cities worth pricing in detail, which takes several slow requests per city.
/// Uses real travel times and rough prices.
/// </summary>
public sealed class DestinationShortlist(CityCatalog catalog, IReachabilityProvider reachability, TimeProvider time, ILogger<DestinationShortlist> logger)
{
    public const int MaxCities = 12;
    /// <summary>Timetables are published a few months ahead; closer than this, they are always there.</summary>
    private const int TimetableDays = 30;

    /// <summary>Keeps one country from filling the list.</summary>
    public const int MaxPerCountry = 4;

    /// <summary>Cities over budget that are still priced, to tell the user how much is missing.</summary>
    private const int MinCities = 3;
    private const double FallbackKmPerHour = 50;
    private const double MaxPopularity = 250;

    private sealed record Candidate(City City, decimal Cost, double Score);

    public bool MayLackTimetable(TripQuery query) => query.CheckIn > KyivTime.Today(time).AddDays(TimetableDays);

    /// <summary>An empty list means nothing can be reached on that day.</summary>
    public async Task<IReadOnlyList<City>> PickAsync(TripQuery query, CancellationToken ct)
    {
        var cities = catalog.Cities.Where(c => c.Destination is not null && c.Slug != query.Origin.Slug).ToList();
        if (query.Destination is { } wanted)
            return MayLackTimetable(query) && (await GetTimesAsync(query, cities, ct)).Count == 0 ? [] : [wanted];

        var times = await GetTimesAsync(query, cities, ct);

        // Without a length, one night is the cheapest trip that can still fit.
        var nights = query.Nights ?? 1;
        // Arrive by midnight before the last night, or there is no night left to spend there.
        var latest = query.Nights is { } n ? TimeSpan.FromHours(24 * n - TransitousRouteProvider.DayStart.Hour) : TimeSpan.MaxValue;

        var candidates = cities
            .Where(c => times.TryGetValue(c.Slug, out var time) && time <= latest)
            .Select(c => new Candidate(c, RoughCost(query, c, nights), Score(c, times[c.Slug])))
            .ToList();

        var affordable = candidates.Where(c => c.Cost <= query.Budget).OrderByDescending(c => c.Score).ToList();
        var varied = affordable.GroupBy(c => c.City.Country).SelectMany(g => g.Take(MaxPerCountry)).OrderByDescending(c => c.Score);
        var cheapestOfTheRest = candidates.Except(affordable).OrderBy(c => c.Cost);

        var picked = varied.Concat(affordable).Distinct().Take(MaxCities).ToList();
        picked.AddRange(cheapestOfTheRest.Take(MinCities - picked.Count));
        return [.. picked.Select(c => c.City)];
    }

    private async Task<IReadOnlyDictionary<string, TimeSpan>> GetTimesAsync(TripQuery query, IReadOnlyList<City> cities, CancellationToken ct)
    {
        try
        {
            return await reachability.GetAsync(query.Origin, query.CheckIn, ct);
        }
        catch (SourceException e)
        {
            logger.LogWarning(e, "Falling back to distances from {City}", query.Origin.Slug);
            return cities.ToDictionary(c => c.Slug, c => TimeSpan.FromHours(Distance(query.Origin, c) / FallbackKmPerHour));
        }
    }

    /// <summary>Well-known cities first, minus the time it takes to get there: a day on the road outweighs any city.</summary>
    private static double Score(City city, TimeSpan time) => city.Popularity / MaxPopularity - time.TotalDays;

    private decimal RoughCost(TripQuery query, City city, int nights)
    {
        var fares = catalog.Transport.Fares;
        var rate = city.Country == query.Origin.Country ? fares.DomesticUkraine : fares.CrossBorder;
        var tickets = 2 * query.People * (rate.Base + rate.PerKm * (decimal)Distance(query.Origin, city));
        var room = catalog.Countries.TryGetValue(city.Country, out var country) ? country.RoomPerNight : 0;
        var daily = query.IncludeDailyCosts ? city.Destination!.DailyPerPerson * query.People * (nights + 1) : 0;

        return tickets + room * Rooms.For(query.People) * nights + daily;
    }

    private static double Distance(City a, City b) => Geo.DistanceKm(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
}
