using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;

namespace Dokudy.Api.Trips;

/// <summary>Prices trips and picks the ones that fit the budget.</summary>
public sealed class TripPlanner(
    CityCatalog catalog, IStayPriceProvider stays, ITransportPriceProvider transport, ILogger<TripPlanner> logger)
{
    /// <summary>Longest trip suggested when no length is given.</summary>
    public const int MaxSuggestedNights = 7;

    /// <summary>Stay length used to estimate how many nights the budget covers.</summary>
    private const int ProbeNights = 3;

    private sealed record CityResult(City City, Trip? Trip, bool Failed = false);

    /// <exception cref="PriceSourceException">The price source failed for every city.</exception>
    public async Task<TripSearchResponse> SearchAsync(TripQuery query, CancellationToken ct = default)
    {
        var results = await Task.WhenAll(catalog.Cities
            .Where(c => c.Destination is not null && c.Slug != query.Origin.Slug)
            .Select(c => SearchCityAsync(query, c, ct)));

        if (results.Length > 0 && results.All(r => r.Failed))
            throw new PriceSourceException("The price source failed for every city.");

        var priced = results.Where(r => r.Trip is not null).Select(r => r.Trip!).ToList();
        var fitting = priced.Where(t => t.Left >= 0).OrderByDescending(t => t.Nights).ThenBy(t => t.Total).ToList();

        return new TripSearchResponse(
            fitting,
            fitting.Count == 0 && priced.Count > 0 ? priced.Min(t => t.Total) : null,
            [.. results.Where(r => r.Trip is null).Select(r => r.City.Name)],
            query.DatesAssumed);
    }

    private async Task<CityResult> SearchCityAsync(TripQuery query, City city, CancellationToken ct)
    {
        try
        {
            return new(city, query.Nights is { } nights
                ? await BuildAsync(query, city, nights, ct)
                : await FindLongestAsync(query, city, ct));
        }
        catch (PriceSourceException e)
        {
            logger.LogWarning(e, "No prices for {City}", city.Slug);
            return new(city, null, Failed: true);
        }
    }

    /// <summary>
    /// Estimates the length from a short stay, then confirms it with a real price.
    /// This usually takes two or three requests per city instead of seven.
    /// </summary>
    private async Task<Trip?> FindLongestAsync(TripQuery query, City city, CancellationToken ct)
    {
        var probe = await BuildAsync(query, city, ProbeNights, ct);
        var nights = probe is null ? 1 : Math.Clamp(Guess(query, probe), 1, MaxSuggestedNights);

        Trip? trip = null;
        for (; nights >= 1; nights--)
        {
            trip = nights == ProbeNights ? probe : await BuildAsync(query, city, nights, ct);
            if (trip is { Left: >= 0 })
                return trip;
        }
        return trip ?? probe;
    }

    private static int Guess(TripQuery query, Trip probe)
    {
        var dailyPerDay = (decimal)probe.Breakdown.Daily.Amount / (ProbeNights + 1);
        var perNight = (decimal)probe.Breakdown.Stay.Amount / ProbeNights + dailyPerDay;
        return (int)Math.Floor(Math.Min((query.Budget - probe.Breakdown.Transport.Amount - dailyPerDay) / perNight, MaxSuggestedNights));
    }

    private async Task<Trip?> BuildAsync(TripQuery query, City city, int nights, CancellationToken ct)
    {
        if (await stays.GetCheapestAsync(city, query.People, query.CheckIn, nights, ct) is not { } stay)
            return null;

        var info = city.Destination!;
        var fare = transport.GetRoundTrip(query.Origin, city, query.People);
        // Four nights means five days: better to overestimate slightly than to overpromise.
        var daily = query.IncludeDailyCosts ? info.DailyPerPerson * query.People * (nights + 1) : 0;

        var breakdown = new TripBreakdown(
            new(RoundUp(fare.Amount), fare.Type, fare.UpdatedAt),
            new(RoundUp(stay.Amount), stay.Type, stay.UpdatedAt),
            new(RoundUp(daily), PriceType.Estimate, catalog.UpdatedAt));
        var total = breakdown.Transport.Amount + breakdown.Stay.Amount + breakdown.Daily.Amount;
        var checkOut = query.CheckIn.AddDays(nights);

        return new Trip(city.Slug, city.Name, city.Country, nights, query.CheckIn, checkOut, total, query.Budget - total,
            stay.Hotel, breakdown, BookingLink.For(info, query.People, query.CheckIn, checkOut));
    }

    /// <summary>Rounds up to tens so the total does not look more precise than it is.</summary>
    private static int RoundUp(decimal amount) => (int)(Math.Ceiling(amount / 10) * 10);
}
