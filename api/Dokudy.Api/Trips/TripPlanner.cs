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

    /// <summary>Failed requests per city that a search without a length puts up with.</summary>
    private const int MaxFailures = 2;

    /// <summary>Less than this is not worth the trip.</summary>
    private static readonly TimeSpan MinTimeInCity = TimeSpan.FromHours(12);

    /// <summary>Arriving between midnight and this hour, a traveller may or may not want a room for the night.</summary>
    private const int NightEndsAt = 5;

    /// <summary>Either a trip or the reason there is none.</summary>
    private sealed record Result(City City, Trip? Trip, UnavailableReason Reason = default, bool OverBudget = false);

    /// <exception cref="SourceException">The sources failed for every city.</exception>
    /// <exception cref="NoTimetableException">There is no timetable for these dates yet.</exception>
    public async Task<TripSearchResponse> SearchAsync(TripQuery query, CancellationToken ct = default)
    {
        var cities = await shortlist.PickAsync(query, ct);
        var results = await Task.WhenAll(cities.Select(c => SearchCityAsync(query, c, ct)));

        if (results.Length > 0 && results.All(r => r is { Trip: null, Reason: UnavailableReason.SourceFailed }))
            throw new SourceException("The sources failed for every city.");

        if (results.All(r => r is { Trip: null, Reason: UnavailableReason.NoRoute })
            && shortlist.MayLackTimetable(query))
            throw new NoTimetableException();

        var priced = results.Where(r => r.Trip is not null).Select(r => r.Trip!).ToList();
        var fitting = priced.Where(t => t.Left >= 0).OrderByDescending(t => t.Nights).ThenBy(t => t.Total).ToList();

        return new TripSearchResponse(
            fitting,
            fitting.Count == 0 && priced.Count > 0 ? priced.Min(t => t.WithoutArrivalNight?.Total ?? t.Total) : null,
            [.. results.Where(r => r.Trip is null).Select(r => new UnavailableCity(r.City.Slug, r.City.Name, r.Reason))],
            query.DatesAssumed);
    }

    private async Task<Result> SearchCityAsync(TripQuery query, City city, CancellationToken ct)
    {
        try
        {
            return query.Nights is { } nights
                ? await BuildAsync(query, city, nights, onlyWithinBudget: false, ct)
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
    /// The way back is a slow request, so it is only looked up for a length that fits the budget.
    /// </summary>
    private async Task<Result> FindLongestAsync(TripQuery query, City city, CancellationToken ct)
    {
        var failures = new List<SourceException>();
        var stayTask = GetProbeAsync();
        var there = await routes.FindAsync(query.Origin, city, query.CheckIn, arriveSameDay: true, notBefore: null, ct);
        var stay = await stayTask;
        if (there is null)
            return new(city, null, UnavailableReason.NoRoute);

        var shortest = StayStart(there).DayNumber - query.CheckIn.DayNumber + 1;
        var longest = Math.Max(shortest, MaxSuggestedNights);
        // One more than estimated: longer stays are often cheaper per night, and checking the price alone is quick.
        var start = stay is null ? shortest : Math.Clamp(Guess(query, city, stay, there) + 1, shortest, longest);

        Result? missing = null;
        int? overBudget = null;
        for (var nights = start; nights >= shortest; nights--)
        {
            if (await TryAsync(nights) is not { } result)
                continue;
            if (result.Trip is { Left: >= 0 })
                return nights == start ? await ExtendAsync(result, nights) : result;
            if (result.Trip is not null || result.OverBudget)
                overBudget = nights;
            else
                missing ??= result;
        }

        if (overBudget is { } cheapest)
            return await BuildAsync(query, city, cheapest, onlyWithinBudget: false, ct);
        return missing ?? throw failures[0];

        async Task<StayQuote?> GetProbeAsync()
        {
            try
            {
                return await stays.GetCheapestAsync(city, query.People, query.CheckIn, ProbeNights, ct);
            }
            catch (SourceException e)
            {
                failures.Add(e);
                return null;
            }
        }

        // One failed length must not hide the others, but a source that keeps failing is down.
        async Task<Result?> TryAsync(int nights)
        {
            try
            {
                return await BuildAsync(query, city, nights, onlyWithinBudget: true, ct);
            }
            catch (SourceException e) when (failures.Count < MaxFailures)
            {
                failures.Add(e);
                return null;
            }
        }

        async Task<Result> ExtendAsync(Result best, int nights)
        {
            try
            {
                while (++nights <= longest)
                {
                    if (await TryAsync(nights) is not { } longer)
                        continue;
                    if (longer.Trip is not { Left: >= 0 })
                        break;
                    best = longer;
                }
            }
            catch (SourceException e)
            {
                logger.LogWarning(e, "Could not price a longer stay in {City}", city.Slug);
            }
            return best;
        }
    }

    /// <summary>Nights away from home that the budget should cover, judging by a short stay.</summary>
    private static int Guess(TripQuery query, City city, StayQuote stay, Journey there)
    {
        var dailyPerDay = query.IncludeDailyCosts ? city.Destination!.DailyPerPerson * query.People : 0;
        var room = stay.Amount / ProbeNights;
        // Nights on the way need no room, and the night of a late arrival can do without one.
        var nightsWithoutRoom = DateOnly.FromDateTime(there.LikelyArrival.DateTime).DayNumber - query.CheckIn.DayNumber;
        var left = query.Budget - 2 * Fare(there, query.People) - dailyPerDay + room * nightsWithoutRoom;
        return (int)Math.Floor(Math.Clamp(left / (room + dailyPerDay), 0, MaxSuggestedNights));
    }

    private async Task<Result> BuildAsync(TripQuery query, City city, int nights, bool onlyWithinBudget, CancellationToken ct)
    {
        // Cities without rooms are ruled out before the slower route requests.
        // The first night may be spent on the way, so it alone does not decide.
        if (await GetStayAsync(query.CheckIn, nights) is null && await GetStayAsync(query.CheckIn.AddDays(1), nights - 1) is null)
            return new(city, null, UnavailableReason.NoAccommodation);
        if (await routes.FindAsync(query.Origin, city, query.CheckIn, arriveSameDay: true, notBefore: null, ct) is not { } there)
            return new(city, null, UnavailableReason.NoRoute);

        var checkIn = StayStart(there);
        var checkOut = query.CheckIn.AddDays(nights);
        var stayNights = checkOut.DayNumber - checkIn.DayNumber;
        if (stayNights < 1)
            return new(city, null, UnavailableReason.NotEnoughTime);

        var arrivesAtNight = checkIn < DateOnly.FromDateTime(there.LikelyArrival.DateTime);
        var stay = await GetStayAsync(checkIn, stayNights);
        // Arriving at night without a room for the rest of it, the traveller can still check in the next day.
        var arrivalNightUnavailable = stay is null && arrivesAtNight;
        if (arrivalNightUnavailable)
            stay = await GetStayAsync(checkIn = checkIn.AddDays(1), --stayNights);
        if (stay is null)
            return new(city, null, UnavailableReason.NoAccommodation);

        // The same stay without the arrival night. Fewer nights can cost more, and then there is nothing to choose from.
        var shorterStay = arrivesAtNight && !arrivalNightUnavailable ? await GetStayAsync(checkIn.AddDays(1), stayNights - 1) : null;
        if (shorterStay is not null && RoundUp(shorterStay.Amount) >= RoundUp(stay.Amount))
            shorterStay = null;

        // Four nights means five days: better to overestimate slightly than to overpromise.
        var daily = query.IncludeDailyCosts ? city.Destination!.DailyPerPerson * query.People * (nights + 1) : 0;
        if (onlyWithinBudget && 2 * Fare(there, query.People) + (shorterStay ?? stay).Amount + daily > query.Budget)
            return new(city, null, OverBudget: true);

        var earliestBack = there.LikelyArrival + MinTimeInCity;
        if (await routes.FindAsync(city, query.Origin, checkOut, arriveSameDay: false, earliestBack, ct) is not { } back)
            return new(city, null, DateOnly.FromDateTime(earliestBack.DateTime) >= checkOut
                ? UnavailableReason.NotEnoughTime
                : UnavailableReason.NoRoute);

        var info = city.Destination!;
        var outbound = ToTripRoute(there, query.People);
        var inbound = ToTripRoute(back, query.People);

        var transport = new CostItem(outbound.Price + inbound.Price, PriceType.Estimate, catalog.UpdatedAt);
        var dailyCosts = new CostItem(RoundUp(daily), PriceType.Estimate, catalog.UpdatedAt);
        int TotalWith(StayQuote quote) => transport.Amount + RoundUp(quote.Amount) + dailyCosts.Amount;

        // When only the price without the arrival night fits, it is the one to show.
        var arrivalNightOverBudget = shorterStay is not null
            && TotalWith(stay) > query.Budget && TotalWith(shorterStay) <= query.Budget;
        if (arrivalNightOverBudget)
            (stay, shorterStay, checkIn, stayNights) = (shorterStay!, null, checkIn.AddDays(1), stayNights - 1);

        var breakdown = new TripBreakdown(transport, ToCost(stay), dailyCosts);
        var total = TotalWith(stay);

        var withoutArrivalNight = shorterStay is null ? null : new LaterCheckIn(
            checkIn.AddDays(1), stayNights - 1, shorterStay.Hotel, ToCost(shorterStay),
            TotalWith(shorterStay), query.Budget - TotalWith(shorterStay),
            BookingLink.For(info, query.People, checkIn.AddDays(1), checkOut));

        return new(city, new Trip(city.Slug, city.Name, city.Country, stayNights, checkIn, checkOut, total, query.Budget - total,
            stay.Hotel, breakdown, outbound, inbound, BookingLink.For(info, query.People, checkIn, checkOut),
            arrivalNightUnavailable, arrivalNightOverBudget, withoutArrivalNight));

        Task<StayQuote?> GetStayAsync(DateOnly from, int count) =>
            count < 1 ? Task.FromResult<StayQuote?>(null) : stays.GetCheapestAsync(city, query.People, from, count, ct);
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

    private static CostItem ToCost(StayQuote stay) => new(RoundUp(stay.Amount), stay.Type, stay.UpdatedAt);

    /// <summary>The first night at the hotel, including one that is partly spent on the way.</summary>
    private static DateOnly StayStart(Journey there) =>
        DateOnly.FromDateTime(there.LikelyArrival.DateTime.AddHours(-NightEndsAt));

    private static decimal Fare(Journey route, int people) => people * route.Legs.Sum(l => l.FarePerPerson);

    /// <summary>Rounds up to tens so the total does not look more precise than it is.</summary>
    private static int RoundUp(decimal amount) => (int)(Math.Ceiling(amount / 10) * 10);
}

/// <summary>The dates are too far ahead: carriers have not published their timetables.</summary>
public sealed class NoTimetableException : Exception;
