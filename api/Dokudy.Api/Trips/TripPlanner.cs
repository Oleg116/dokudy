using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;
using Dokudy.Api.Routing;

namespace Dokudy.Api.Trips;

/// <summary>Prices trips and picks the ones that fit the budget.</summary>
public sealed class TripPlanner(
    CityCatalog catalog, DestinationShortlist shortlist, IStayPriceProvider stays, IRouteProvider routes, ILogger<TripPlanner> logger)
{
    /// <summary>Longest trip suggested when no length is given.</summary>
    public const int MaxSuggestedNights = 7;

    /// <summary>Stay length used to estimate how many nights the budget covers.</summary>
    private const int ProbeNights = 3;

    /// <summary>Either a trip or the reason there is none.</summary>
    private sealed record Result(City City, Trip? Trip, UnavailableReason Reason = default);

    /// <exception cref="SourceException">The sources failed for every city.</exception>
    public async Task<TripSearchResponse> SearchAsync(TripQuery query, CancellationToken ct = default)
    {
        var cities = await shortlist.PickAsync(query, ct);
        var results = await Task.WhenAll(cities.Select(c => SearchCityAsync(query, c, ct)));

        if (results.Length > 0 && results.All(r => r is { Trip: null, Reason: UnavailableReason.SourceFailed }))
            throw new SourceException("The sources failed for every city.");

        var priced = results.Where(r => r.Trip is not null).Select(r => r.Trip!).ToList();
        var fitting = priced.Where(t => t.Left >= 0).OrderByDescending(t => t.Nights).ThenBy(t => t.Total).ToList();

        return new TripSearchResponse(
            fitting,
            fitting.Count == 0 && priced.Count > 0 ? priced.Min(t => t.Total) : null,
            [.. results.Where(r => r.Trip is null).Select(r => new UnavailableCity(r.City.Slug, r.City.Name, r.Reason))],
            query.DatesAssumed);
    }

    private async Task<Result> SearchCityAsync(TripQuery query, City city, CancellationToken ct)
    {
        try
        {
            return query.Nights is { } nights
                ? await BuildAsync(query, city, nights, ct)
                : await FindLongestAsync(query, city, ct);
        }
        catch (SourceException e)
        {
            logger.LogWarning(e, "Could not price {City}", city.Slug);
            return new(city, null, UnavailableReason.SourceFailed);
        }
    }

    /// <summary>
    /// Estimates the length from a short stay, then confirms it with a real price.
    /// The way back is only looked up for the final length.
    /// </summary>
    private async Task<Result> FindLongestAsync(TripQuery query, City city, CancellationToken ct)
    {
        var stay = stays.GetCheapestAsync(city, query.People, query.CheckIn, ProbeNights, ct);
        var there = routes.FindAsync(query.Origin, city, query.CheckIn, arriveSameDay: true, ct);
        await Task.WhenAll(stay, there);
        if (there.Result is null)
            return new(city, null, UnavailableReason.NoRoute);

        var nights = stay.Result is null ? 1 : Math.Clamp(Guess(query, city, stay.Result, there.Result), 1, MaxSuggestedNights);
        Result? last = null, missing = null;
        for (; nights >= 1; nights--)
        {
            var result = await BuildAsync(query, city, nights, ct);
            if (result.Trip is { Left: >= 0 })
                return result;
            if (result.Trip is null)
                missing ??= result;
            else
                last = result;
        }
        return last ?? missing!;
    }

    private static int Guess(TripQuery query, City city, StayQuote stay, Journey there)
    {
        var tickets = 2 * query.People * there.Legs.Sum(l => l.FarePerPerson);
        var dailyPerDay = query.IncludeDailyCosts ? city.Destination!.DailyPerPerson * query.People : 0;
        var perNight = stay.Amount / ProbeNights + dailyPerDay;
        return (int)Math.Floor(Math.Min((query.Budget - tickets - dailyPerDay) / perNight, MaxSuggestedNights));
    }

    private async Task<Result> BuildAsync(TripQuery query, City city, int nights, CancellationToken ct)
    {
        if (await stays.GetCheapestAsync(city, query.People, query.CheckIn, nights, ct) is not { } stay)
            return new(city, null, UnavailableReason.NoAccommodation);

        var checkOut = query.CheckIn.AddDays(nights);
        var there = await routes.FindAsync(query.Origin, city, query.CheckIn, arriveSameDay: true, ct);
        var back = there is null ? null : await routes.FindAsync(city, query.Origin, checkOut, arriveSameDay: false, ct);
        // On a short trip far away, the way back can leave before the traveller arrives.
        if (there is null || back is null || back.Departure <= there.Arrival)
            return new(city, null, UnavailableReason.NoRoute);

        var info = city.Destination!;
        var outbound = ToTripRoute(there, query.People);
        var inbound = ToTripRoute(back, query.People);
        // Four nights means five days: better to overestimate slightly than to overpromise.
        var daily = query.IncludeDailyCosts ? info.DailyPerPerson * query.People * (nights + 1) : 0;

        var breakdown = new TripBreakdown(
            new(outbound.Price + inbound.Price, PriceType.Estimate, catalog.UpdatedAt),
            new(RoundUp(stay.Amount), stay.Type, stay.UpdatedAt),
            new(RoundUp(daily), PriceType.Estimate, catalog.UpdatedAt));
        var total = breakdown.Transport.Amount + breakdown.Stay.Amount + breakdown.Daily.Amount;

        return new(city, new Trip(city.Slug, city.Name, city.Country, nights, query.CheckIn, checkOut, total, query.Budget - total,
            stay.Hotel, breakdown, outbound, inbound, BookingLink.For(info, query.People, query.CheckIn, checkOut)));
    }

    private static TripRoute ToTripRoute(Journey route, int people)
    {
        var legs = route.Legs.Select(l => new TripLeg(
            l.Mode, l.Line, l.Operator, l.From.Name, l.To.Name, l.Departure, l.Arrival,
            (int)(l.Arrival - l.Departure).TotalMinutes,
            RoundUp(l.FarePerPerson * people), PriceType.Estimate,
            ToBorderCrossing(l.BorderDelay))).ToList();

        return new TripRoute(route.Departure, route.Arrival,
            new RouteDuration(route.ScheduledMinutes, route.LikelyMinutes, route.WorstMinutes),
            route.Transfers, route.ConnectionAtRisk, legs.Sum(l => l.Price), legs);
    }

    private static BorderCrossing? ToBorderCrossing(BorderDelay? delay) => delay switch
    {
        null => null,
        { Statistics: { } s } => new(delay.LikelyMinutes, delay.WorstMinutes, BorderDelaySource.Nakordoni,
            s.Crossing, s.UpdatedAt, "https://nakordoni.eu/"),
        _ => new(delay.LikelyMinutes, delay.WorstMinutes, BorderDelaySource.Estimate, null, null, null)
    };

    /// <summary>Rounds up to tens so the total does not look more precise than it is.</summary>
    private static int RoundUp(decimal amount) => (int)(Math.Ceiling(amount / 10) * 10);
}
