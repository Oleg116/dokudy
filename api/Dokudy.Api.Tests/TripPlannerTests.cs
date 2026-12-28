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

    private bool _noTimetable;
    private readonly Clock _clock = new(new(2027, 1, 20, 12, 0, 0, TimeSpan.Zero));

    private Task<TripSearchResponse> Search(int budget, int people = 1, int? nights = 4, bool daily = true, City? destination = null)
    {
        var catalog = new CityCatalog(FakeStays.Updated, FakeRoutes.Estimates, [Home, Cheap, Pricey, OriginOnly]);
        var shortlist = new DestinationShortlist(catalog, new FakeReachability(catalog) { Hours = _ => _noTimetable ? null : 5 }, _clock, NullLogger<DestinationShortlist>.Instance);
        var planner = new TripPlanner(catalog, shortlist, _stays, _routes, NullLogger<TripPlanner>.Instance);
        return planner.SearchAsync(new(budget, Home, people, nights, CheckIn, false, daily, destination), TestContext.Current.CancellationToken);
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

    [Theory]
    // Leaves at 09:00 both ways.
    [InlineData(10, 1, null)] // Arrives at 19:00, 14 hours before the way back.
    [InlineData(13, 1, UnavailableReason.NotEnoughTime)] // Arrives at 22:00, 11 hours before.
    [InlineData(29.5, 1, UnavailableReason.NotEnoughTime)] // Arrives after the way back.
    [InlineData(29.5, 2, null)]
    public async Task Trip_without_time_in_the_city_is_not_offered(double hours, int nights, UnavailableReason? reason)
    {
        _routes.Hours = hours;
        var response = await Search(900_000, nights: nights);

        Assert.Equal(reason is null, response.Trips.Count > 0);
        Assert.All(response.Unavailable, u => Assert.Equal(reason, u.Reason));
    }

    [Fact]
    public async Task Night_on_the_way_is_not_paid_at_the_hotel()
    {
        // Leaves on the 30th at 21:00 and arrives on the 31st at 07:00.
        (_routes.DepartsAt, _routes.Hours) = (new(21, 0), 10);
        var trip = (await Search(900_000, nights: 3)).Trips.Single(t => t.CitySlug == "cheap");

        Assert.Equal((CheckIn.AddDays(1), CheckIn.AddDays(3), 2), (trip.CheckIn, trip.CheckOut, trip.Nights));
        Assert.Equal(1000, trip.Breakdown.Stay.Amount);
        Assert.Equal(200 * 4, trip.Breakdown.Daily.Amount);
        Assert.Contains("checkin=2027-01-31&checkout=2027-02-02", trip.BookingUrl);
    }

    [Fact]
    public async Task Arriving_in_the_middle_of_the_night_gives_a_price_with_and_without_that_night()
    {
        // Arrives at 03:00.
        (_routes.DepartsAt, _routes.Hours) = (new(21, 0), 6);
        var trip = (await Search(10_000, nights: 3)).Trips.Single(t => t.CitySlug == "cheap");
        var later = trip.WithoutArrivalNight!;

        // 1000 for tickets, 500 a night and four days for 200.
        Assert.Equal((CheckIn, 3, 3300), (trip.CheckIn, trip.Nights, trip.Total));
        Assert.Equal((CheckIn.AddDays(1), 2, 1000, 2800, 7200), (later.CheckIn, later.Nights, later.Stay.Amount, later.Total, later.Left));
        Assert.Contains("checkin=2027-01-31&checkout=2027-02-02", later.BookingUrl);
    }

    [Theory]
    // Three nights cost 3300, without the arrival night 2800.
    [InlineData(3300, 3, false)]
    [InlineData(3299, 2, true)]
    [InlineData(2800, 2, true)]
    public async Task Trip_that_fits_only_without_the_arrival_night_is_offered_that_way(int budget, int nights, bool overBudget)
    {
        (_routes.DepartsAt, _routes.Hours) = (new(21, 0), 6);
        var trip = Assert.Single((await Search(budget, nights: 3)).Trips);

        Assert.Equal((nights, overBudget, overBudget), (trip.Nights, trip.ArrivalNightOverBudget, trip.WithoutArrivalNight is null));
        Assert.InRange(trip.Total, 0, budget);
    }

    [Fact]
    public async Task Minimum_budget_counts_the_price_without_the_arrival_night()
    {
        (_routes.DepartsAt, _routes.Hours) = (new(21, 0), 6);
        Assert.Equal(2800, (await Search(2799, nights: 3)).MinimumBudget);
    }

    [Fact]
    public async Task Night_arrival_without_a_room_that_night_checks_in_the_next_day_and_says_so()
    {
        (_routes.DepartsAt, _routes.Hours, _stays.FullOn) = (new(21, 0), 6, CheckIn);
        var trip = (await Search(10_000, nights: 3)).Trips.Single(t => t.CitySlug == "cheap");

        Assert.True(trip.ArrivalNightUnavailable);
        Assert.Null(trip.WithoutArrivalNight);
        Assert.Equal((CheckIn.AddDays(1), 2, 2800), (trip.CheckIn, trip.Nights, trip.Total));
    }

    [Theory]
    [InlineData(6, 1)] // Arrives at 03:00, and there is no other night.
    [InlineData(2, 3)] // Arrives at 23:00: a night outside is not an option.
    public async Task Otherwise_no_room_on_arrival_means_no_trip(double hours, int nights)
    {
        (_routes.DepartsAt, _routes.Hours, _stays.FullOn) = (new(21, 0), hours, CheckIn);
        var response = await Search(900_000, nights: nights);

        Assert.Empty(response.Trips);
        Assert.All(response.Unavailable, u => Assert.Equal(UnavailableReason.NoAccommodation, u.Reason));
    }

    [Fact]
    public async Task Room_is_not_needed_for_a_night_on_the_way()
    {
        // Arrives on the second day at 07:00; the first night is sold out.
        (_routes.DepartsAt, _routes.Hours, _stays.FullOn) = (new(21, 0), 10, CheckIn);
        Assert.All((await Search(900_000, nights: 3)).Trips, t => Assert.False(t.ArrivalNightUnavailable));
        Assert.Equal(2, (await Search(900_000, nights: 3)).Trips.Count);
    }

    [Fact]
    public async Task Price_without_the_arrival_night_is_left_out_unless_it_is_lower()
    {
        (_routes.DepartsAt, _routes.Hours) = (new(21, 0), 6);
        _stays.PerNight = (_, nights) => nights == 2 ? 900 : 500;
        Assert.All((await Search(900_000, nights: 3)).Trips, t => Assert.Null(t.WithoutArrivalNight));
    }

    [Theory]
    [InlineData(21, 2.9, 3)] // Arrives at 23:54.
    [InlineData(21, 8, 3)] // Arrives at 05:00.
    [InlineData(21, 6, 1)] // Arrives at 03:00, but there is no other night.
    public async Task Otherwise_there_is_one_price(int departsAt, double hours, int nights)
    {
        (_routes.DepartsAt, _routes.Hours) = (new(departsAt, 0), hours);
        Assert.All((await Search(900_000, nights: nights)).Trips, t => Assert.Null(t.WithoutArrivalNight));
    }

    [Fact]
    public async Task Without_nights_a_night_on_the_way_leaves_at_least_one_at_the_hotel()
    {
        (_routes.DepartsAt, _routes.Hours) = (new(21, 0), 10);
        // Two days away: 1000 for tickets, one night for 500 and three days for 200.
        Assert.Equal(1, (await Search(2100, nights: null)).Trips.Single(t => t.CitySlug == "cheap").Nights);
    }

    [Fact]
    public async Task Chosen_city_is_the_only_one_searched()
    {
        var response = await Search(900_000, destination: Pricey);

        Assert.Equal("pricey", Assert.Single(response.Trips).CitySlug);
        Assert.All(_stays.Calls, c => Assert.Equal("pricey", c.City));
    }

    [Theory]
    [InlineData("2026-12-20", true)]
    [InlineData("2027-01-20", false)]
    public async Task No_routes_far_ahead_means_no_timetable(string today, bool noTimetable)
    {
        _routes.Missing = _ => true;
        _clock.Current = DateTimeOffset.Parse(today + "T12:00:00Z");

        if (noTimetable)
            await Assert.ThrowsAsync<NoTimetableException>(() => Search(9000));
        else
            Assert.Equal(2, (await Search(9000)).Unavailable.Count);
    }

    [Fact]
    public async Task Without_nights_a_missing_way_back_shortens_the_trip()
    {
        _routes.NoWayBackOn = CheckIn.AddDays(5);

        Assert.Equal(4, (await Search(4700, nights: null)).Trips.Single(t => t.CitySlug == "cheap").Nights);
    }

    [Fact]
    public async Task Chosen_city_without_a_timetable_is_not_priced()
    {
        // Sources reject such dates with an error, which would look like a failure.
        (_noTimetable, _clock.Current, _stays.Failing) = (true, new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero), _ => true);
        await Assert.ThrowsAsync<NoTimetableException>(() => Search(9000, destination: Cheap));
    }

    [Theory]
    [InlineData(5, 4)] // Five nights fit, but only four can be priced.
    [InlineData(3, 5)] // The request used for the estimate.
    public async Task Without_nights_one_failed_length_does_not_hide_the_others(int failing, int nights)
    {
        _stays.FailingNights = n => n == failing;
        Assert.Equal(nights, (await Search(4700, nights: null, destination: Cheap)).Trips.Single().Nights);
    }

    [Fact]
    public async Task Without_nights_a_source_that_is_down_is_not_asked_seven_times()
    {
        _stays.Failing = _ => true;

        await Assert.ThrowsAsync<SourceException>(() => Search(900_000, nights: null, destination: Cheap));
        Assert.InRange(_stays.Calls.Count, 1, 3);
    }

    [Fact]
    public async Task Without_nights_the_estimate_counts_on_skipping_the_arrival_night()
    {
        // Arrives at 03:00. Five nights away without the first one: 1000 + 4 x 500 + 6 x 200.
        (_routes.DepartsAt, _routes.Hours) = (new(21, 0), 6);
        var trip = (await Search(4200, nights: null, destination: Cheap)).Trips.Single();

        Assert.Equal((4, 4200, true), (trip.Nights, trip.Total, trip.ArrivalNightOverBudget));
    }

    [Fact]
    public async Task Without_nights_cheaper_long_stays_are_found()
    {
        // Three nights suggest three, but seven cost 1000 + 700 + 1600.
        _stays.PerNight = (_, nights) => nights > 3 ? 100 : 500;
        Assert.Equal(7, (await Search(3300, nights: null, destination: Cheap)).Trips.Single().Nights);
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
