using System.ComponentModel;
using Dokudy.Api.Pricing;
using Dokudy.Api.Routing;

namespace Dokudy.Api.Trips;

public sealed record TripSearchRequest
{
    [Description("Budget for the whole trip and all travellers, UAH.")]
    public required int Budget { get; init; }

    [Description("Starting city, a slug from GET /api/origins.")]
    public required string Origin { get; init; }

    [Description("Only this city, a slug from GET /api/destinations. Without it the best cities within the budget are chosen.")]
    public string? Destination { get; init; }

    [Description("Number of adults, 1 to 8.")]
    public int People { get; init; } = 1;

    [Description("Nights away from home, 1 to 30, including any spent on the way there. Without nights or checkOut, the longest affordable trip of up to 7 nights is chosen.")]
    public int? Nights { get; init; }

    [Description("The day the trip starts. Defaults to the Friday of next week.")]
    public DateOnly? CheckIn { get; init; }

    [Description("The day of the way back. Requires checkIn.")]
    public DateOnly? CheckOut { get; init; }

    [Description("Whether to include food and local transport.")]
    public bool IncludeDailyCosts { get; init; } = true;
}

/// <param name="Trips">Trips that fit the budget.</param>
/// <param name="MinimumBudget">When nothing fits: the cost of the cheapest matching trip.</param>
/// <param name="Unavailable">Cities that could not be priced, and why.</param>
/// <param name="DatesAssumed">True when the request had no check-in date and the default was used.</param>
public sealed record TripSearchResponse(
    IReadOnlyList<Trip> Trips, int? MinimumBudget, IReadOnlyList<UnavailableCity> Unavailable, bool DatesAssumed);

public enum UnavailableReason
{
    NoAccommodation,
    NoRoute,
    /// <summary>The way takes so long that almost no time would be left in the city.</summary>
    NotEnoughTime,
    SourceFailed
}

public sealed record UnavailableCity(string CitySlug, string City, UnavailableReason Reason);

/// <param name="Nights">Nights at the hotel; a night on the way there is not one of them.</param>
/// <param name="CheckIn">Hotel check-in: the day after departure when the way there takes a night.</param>
/// <param name="Hotel">Hotel the stay price is based on.</param>
/// <param name="ArrivalNightUnavailable">
/// True when the traveller arrives between midnight and 5:00 and there is no room for the rest of that night,
/// so the stay starts the next day.
/// </param>
/// <param name="ArrivalNightOverBudget">
/// True when the traveller arrives between midnight and 5:00 and the trip only fits the budget without a room for
/// the rest of that night, so the stay starts the next day.
/// </param>
/// <param name="WithoutArrivalNight">
/// Set when the traveller arrives between midnight and 5:00: the same trip without a room for the rest of that night,
/// if that is cheaper.
/// </param>
/// <param name="Outbound">The way there, on the first day of the trip.</param>
/// <param name="Inbound">The way back, on the check-out date.</param>
public sealed record Trip(
    string CitySlug,
    string City,
    string Country,
    int Nights,
    DateOnly CheckIn,
    DateOnly CheckOut,
    int Total,
    int Left,
    string? Hotel,
    TripBreakdown Breakdown,
    TripRoute Outbound,
    TripRoute Inbound,
    string BookingUrl,
    bool ArrivalNightUnavailable,
    bool ArrivalNightOverBudget,
    LaterCheckIn? WithoutArrivalNight);

/// <summary>What changes when the hotel is booked from the next day.</summary>
/// <param name="Stay">Accommodation for the remaining nights.</param>
/// <param name="Total">Total for the whole trip.</param>
public sealed record LaterCheckIn(
    DateOnly CheckIn, int Nights, string? Hotel, CostItem Stay, int Total, int Left, string BookingUrl);

/// <param name="Transport">All tickets there and back; the sum of the leg prices.</param>
/// <param name="Stay">Accommodation for all nights.</param>
/// <param name="Daily">Food and local transport.</param>
public sealed record TripBreakdown(CostItem Transport, CostItem Stay, CostItem Daily);

/// <param name="Amount">Total for all travellers, UAH.</param>
public sealed record CostItem(int Amount, PriceType PriceType, DateOnly UpdatedAt);

/// <param name="ConnectionAtRisk">True when a likely border delay is longer than the change that follows it.</param>
/// <param name="Price">Tickets for all travellers, UAH.</param>
public sealed record TripRoute(
    DateTimeOffset Departure, DateTimeOffset Arrival, RouteDuration Duration, int Transfers,
    bool ConnectionAtRisk, int Price, IReadOnlyList<TripLeg> Legs);

/// <param name="ScheduledMinutes">According to the timetable.</param>
/// <param name="LikelyMinutes">With a usual border delay. Same as scheduled within one country.</param>
/// <param name="WorstMinutes">With a long queue at the border.</param>
public sealed record RouteDuration(int ScheduledMinutes, int LikelyMinutes, int WorstMinutes);

/// <param name="Price">Tickets for all travellers, UAH.</param>
/// <param name="Border">Set when the leg crosses the Ukrainian border.</param>
public sealed record TripLeg(
    LegMode Mode, string? Line, string? Operator, string From, string To,
    DateTimeOffset Departure, DateTimeOffset Arrival, int DurationMinutes,
    int Price, PriceType PriceType, BorderCrossing? Border);

public enum BorderDelaySource { Estimate, Nakordoni }

/// <summary>Expected time lost at the border on top of the timetable. An estimate, not official information.</summary>
/// <param name="Crossing">The crossing the bus most likely uses. Set only for Nakordoni data.</param>
/// <param name="UpdatedAt">Must be shown next to Nakordoni data.</param>
/// <param name="SourceUrl">Must be linked as "Data by nakordoni.eu" next to the data.</param>
public sealed record BorderCrossing(
    int LikelyDelayMinutes, int WorstDelayMinutes, BorderDelaySource Source,
    string? Crossing, DateTimeOffset? UpdatedAt, string? SourceUrl);
