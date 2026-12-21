using System.ComponentModel;
using Dokudy.Api.Pricing;

namespace Dokudy.Api.Trips;

public sealed record TripSearchRequest
{
    [Description("Budget for the whole trip and all travellers, UAH.")]
    public required int Budget { get; init; }

    [Description("Starting city, a slug from GET /api/origins.")]
    public required string Origin { get; init; }

    [Description("Number of adults, 1 to 8.")]
    public int People { get; init; } = 1;

    [Description("Number of nights, 1 to 30. Without nights or checkOut, the longest affordable trip of up to 7 nights is chosen.")]
    public int? Nights { get; init; }

    [Description("Check-in date. Defaults to the first Friday at least two weeks away.")]
    public DateOnly? CheckIn { get; init; }

    [Description("Check-out date. Requires checkIn.")]
    public DateOnly? CheckOut { get; init; }

    [Description("Whether to include food and local transport.")]
    public bool IncludeDailyCosts { get; init; } = true;
}

/// <param name="Trips">Trips that fit the budget.</param>
/// <param name="MinimumBudget">When nothing fits: the cost of the cheapest matching trip.</param>
/// <param name="CitiesWithoutPrices">Cities with no prices for these dates.</param>
/// <param name="DatesAssumed">True when the request had no check-in date and the default was used.</param>
public sealed record TripSearchResponse(
    IReadOnlyList<Trip> Trips, int? MinimumBudget, IReadOnlyList<string> CitiesWithoutPrices, bool DatesAssumed);

/// <param name="Hotel">Hotel the stay price is based on.</param>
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
    string BookingUrl);

/// <param name="Transport">Round-trip transport.</param>
/// <param name="Stay">Accommodation for all nights.</param>
/// <param name="Daily">Food and local transport.</param>
public sealed record TripBreakdown(CostItem Transport, CostItem Stay, CostItem Daily);

/// <param name="Amount">Total for all travellers, UAH.</param>
public sealed record CostItem(int Amount, PriceType PriceType, DateOnly UpdatedAt);
