using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;
using Dokudy.Api.Routing;
using Dokudy.Api.Trips;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dokudy.Api.Tests;

public class TripPlannerTests
{
    private static readonly DateOnly CheckIn = new(2027, 1, 30);
    private static readonly City Home = new("home", "Home", "UA", 50, 30, new("Home", 1, 1));

    // Transport 1000 per person, room 500, daily 200: 4 nights for one = 1000 + 2000 + 1000.
    private static readonly City Cheap = new("cheap", "Cheap", "UA", 50, 25, new("Cheap", 200, 1));
    private static readonly City Pricey = new("pricey", "Pricey", "PL", 49, 25, new("Pricey", 200, 1));
    private static readonly City OriginOnly = new("origin-only", "Origin only", "UA", 49, 36);

    private readonly FakeRoutes _routes = new();
    private readonly FakeStays _stays = new() { PerNight = (c, _) => c == Pricey ? 3000 : 500 };

    private Task<TripSearchResponse> Search(int budget, int people = 1, int? nights = 4, bool daily = true)
    {
        var catalog = new CityCatalog(FakeStays.Updated, FakeRoutes.Estimates, [Home, Cheap, Pricey, OriginOnly]);
        var shortlist = new DestinationShortlist(catalog, new FakeReachability(catalog), NullLogger<DestinationShortlist>.Instance);
        var planner = new TripPlanner(catalog, shortlist, _stays, _routes, NullLogger<TripPlanner>.Instance);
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
            Assert.Equal("pricey", Assert.Single(r.Unavailable).CitySlug);
            Assert.Equal("cheap", Assert.Single(r.Trips).CitySlug);
        });
        Assert.Equal(UnavailableReason.NoAccommodation, noRooms.Unavailable[0].Reason);
        Assert.Equal(UnavailableReason.SourceFailed, failed.Unavailable[0].Reason);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(null)]
    public async Task City_without_a_route_is_reported(int? nights)
    {
        _routes.Missing = c => c == Pricey;
        var response = await Search(900_000, nights: nights);

        Assert.Equal(new UnavailableCity("pricey", "Pricey", UnavailableReason.NoRoute), Assert.Single(response.Unavailable));
        Assert.Equal("cheap", Assert.Single(response.Trips).CitySlug);
    }

    [Fact]
    public async Task Trip_that_ends_before_it_starts_is_not_offered()
    {
        _routes.Hours = 30;

        Assert.Empty((await Search(900_000, nights: 1)).Trips);
        Assert.NotEmpty((await Search(900_000, nights: 2)).Trips);
    }

    [Fact]
    public async Task Without_nights_a_missing_way_back_shortens_the_trip()
    {
        _routes.NoWayBackOn = CheckIn.AddDays(5);

        Assert.Equal(4, (await Search(4700, nights: null)).Trips.Single(t => t.CitySlug == "cheap").Nights);
    }

    [Fact]
    public async Task Trip_has_a_route_each_way_and_leg_prices_add_up()
    {
        var trip = Assert.Single((await Search(9000, people: 2)).Trips);

        Assert.Equal((CheckIn, CheckIn.AddDays(4)),
            (DateOnly.FromDateTime(trip.Outbound.Departure.DateTime), DateOnly.FromDateTime(trip.Inbound.Departure.DateTime)));
        Assert.Equal(["Home", "Cheap"], [trip.Outbound.Legs[0].From, trip.Outbound.Legs[^1].To]);
        Assert.Equal(["Cheap", "Home"], [trip.Inbound.Legs[0].From, trip.Inbound.Legs[^1].To]);
        Assert.Equal(trip.Breakdown.Transport.Amount, trip.Outbound.Legs.Concat(trip.Inbound.Legs).Sum(l => l.Price));
        Assert.Equal(2000, trip.Breakdown.Transport.Amount);
    }

    [Fact]
    public async Task When_every_city_fails_the_search_fails()
    {
        _stays.Failing = _ => true;
        await Assert.ThrowsAsync<SourceException>(() => Search(9000));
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
    [InlineData("2026-12-21", "2027-01-01")] // Monday
    [InlineData("2026-12-25", "2027-01-01")] // Friday
    [InlineData("2026-12-27", "2027-01-01")] // Sunday
    public void Default_check_in_is_the_friday_of_next_week(string today, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), TripSearchValidator.DefaultCheckIn(DateOnly.Parse(today)));
}
