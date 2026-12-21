using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;
using Dokudy.Api.Trips;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dokudy.Api.Tests;

public class TripPlannerTests
{
    private static readonly DateOnly CheckIn = new(2027, 1, 30);
    private static readonly City Home = new("home", "Home", "UA", 50, 30, new("Home", 1, 0, 1));

    // Transport 1000 per person, room 500, daily 200: 4 nights for one = 1000 + 2000 + 1000.
    private static readonly City Cheap = new("cheap", "Cheap", "UA", 50, 25, new("Cheap", 200, 0, 1));
    private static readonly City Pricey = new("pricey", "Pricey", "PL", 49, 25, new("Pricey", 200, 0, 1));
    private static readonly City OriginOnly = new("origin-only", "Origin only", "UA", 49, 36);

    private readonly FakeStays _stays = new() { PerNight = (c, _) => c == Pricey ? 3000 : 500 };

    private sealed class FlatFare : ITransportPriceProvider
    {
        public TransportQuote GetRoundTrip(City origin, City destination, int people) =>
            new(1000 * people, PriceType.Estimate, FakeStays.Updated);
    }

    private Task<TripSearchResponse> Search(int budget, int people = 1, int? nights = 4, bool daily = true)
    {
        var catalog = new CityCatalog(FakeStays.Updated, new(0, 0, 1), [Home, Cheap, Pricey, OriginOnly]);
        var planner = new TripPlanner(catalog, _stays, new FlatFare(), NullLogger<TripPlanner>.Instance);
        return planner.SearchAsync(new(budget, Home, people, nights, CheckIn, false, daily), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Total_is_transport_plus_stay_plus_daily()
    {
        var trip = Assert.Single((await Search(5000)).Trips);

        Assert.Equal("cheap", trip.CitySlug);
        Assert.Equal((1000, 2000, 1000), (trip.Breakdown.Transport.Amount, trip.Breakdown.Stay.Amount, trip.Breakdown.Daily.Amount));
        Assert.Equal(PriceType.Sandbox, trip.Breakdown.Stay.PriceType);
        Assert.Equal(PriceType.Estimate, trip.Breakdown.Transport.PriceType);
        Assert.Equal((4000, 1000, "Hotel"), (trip.Total, trip.Left, trip.Hotel));
    }

    [Fact]
    public async Task Trip_costing_exactly_the_budget_fits() =>
        Assert.Equal(0, Assert.Single((await Search(4000)).Trips).Left);

    [Fact]
    public async Task When_nothing_fits_minimum_budget_is_returned()
    {
        var response = await Search(3999);

        Assert.Empty(response.Trips);
        Assert.Equal(4000, response.MinimumBudget);
    }

    [Fact]
    public async Task When_nothing_fits_without_nights_minimum_is_the_one_night_trip() =>
        Assert.Equal(1000 + 500 + 400, (await Search(100, nights: null)).MinimumBudget);

    [Theory]
    // n nights = 1000 + 500n + 200(n + 1): 4 nights cost 4000, 5 nights cost 4700.
    [InlineData(4699, 4)]
    [InlineData(4700, 5)]
    [InlineData(900_000, TripPlanner.MaxSuggestedNights)]
    public async Task Without_nights_the_longest_trip_within_budget_is_chosen(int budget, int nights) =>
        Assert.Equal(nights, (await Search(budget, nights: null)).Trips.Single(t => t.CitySlug == "cheap").Nights);

    [Fact]
    public async Task Suggested_length_is_confirmed_by_a_real_price()
    {
        // Longer stays cost more than the three-night price suggests.
        _stays.PerNight = (_, nights) => nights > 3 ? 900 : 500;

        var trip = (await Search(4700, nights: null)).Trips.First(t => t.CitySlug == "cheap");

        Assert.Equal(3, trip.Nights);
        Assert.True(trip.Total <= 4700);
    }

    [Fact]
    public async Task City_without_prices_is_named_and_does_not_break_the_rest()
    {
        _stays.PerNight = (c, _) => c == Pricey ? null : 500;
        var noRooms = await Search(9000);
        _stays.Failing = c => c == Pricey;
        var failed = await Search(9000);

        Assert.All([noRooms, failed], r =>
        {
            Assert.Equal(["Pricey"], r.CitiesWithoutPrices);
            Assert.Equal("cheap", Assert.Single(r.Trips).CitySlug);
        });
    }

    [Fact]
    public async Task When_every_city_fails_the_search_fails()
    {
        _stays.Failing = _ => true;
        await Assert.ThrowsAsync<PriceSourceException>(() => Search(9000));
    }

    [Fact]
    public async Task Daily_costs_can_be_switched_off()
    {
        var trip = Assert.Single((await Search(3000, daily: false)).Trips);
        Assert.Equal((0, 3000), (trip.Breakdown.Daily.Amount, trip.Total));
    }

    [Fact]
    public async Task Origin_and_origin_only_cities_are_not_offered() =>
        Assert.Equal(["cheap", "pricey"], (await Search(900_000)).Trips.Select(t => t.CitySlug));

    [Fact]
    public async Task Booking_link_carries_dates_and_people()
    {
        var trip = Assert.Single((await Search(9000, people: 2)).Trips);

        Assert.Equal(new DateOnly(2027, 2, 3), trip.CheckOut);
        Assert.Contains("ss=Cheap&group_adults=2&no_rooms=1", trip.BookingUrl);
        Assert.Contains("checkin=2027-01-30&checkout=2027-02-03", trip.BookingUrl);
    }

    [Theory]
    [InlineData("2026-12-21", "2027-01-08")] // Monday
    [InlineData("2026-12-25", "2027-01-08")] // Friday
    public void Default_check_in_is_a_friday_at_least_two_weeks_away(string today, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), TripSearchValidator.DefaultCheckIn(DateOnly.Parse(today)));
}
