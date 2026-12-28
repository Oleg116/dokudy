using Dokudy.Api.Catalog;
using Dokudy.Api.Trips;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dokudy.Api.Tests;

public class DestinationShortlistTests
{
    private static readonly City Home = new("home", "Home", "UA", 50, 30);

    private static City Make(string slug, string country, int popularity = 100, double longitude = 25, decimal daily = 200) =>
        new(slug, slug, country, 50, longitude, new(slug, daily, 1), Popularity: popularity);

    private static async Task<string[]> Pick(
        City[] cities, int budget = 100_000, int? nights = 3, Action<FakeReachability>? setUp = null)
    {
        var catalog = new CityCatalog(FakeStays.Updated, FakeRoutes.Estimates, [Home, .. cities]);
        var reachability = new FakeReachability(catalog);
        setUp?.Invoke(reachability);
        var shortlist = new DestinationShortlist(catalog, reachability, new Clock(new(2027, 1, 20, 12, 0, 0, TimeSpan.Zero)), NullLogger<DestinationShortlist>.Instance);
        var picked = await shortlist.PickAsync(
            new(budget, Home, 1, nights, new(2027, 1, 30), false, true), TestContext.Current.CancellationToken);
        return [.. picked.Select(c => c.Slug)];
    }

    [Fact]
    public async Task Cities_out_of_reach_are_left_out() =>
        Assert.Equal(["near"], await Pick([Make("near", "PL"), Make("far", "PL")],
            setUp: r => r.Hours = c => c.Slug == "far" ? null : 5));

    [Fact]
    public async Task Well_known_and_close_cities_come_first() =>
        Assert.Equal(["famous", "close", "distant"], await Pick(
            [Make("distant", "PL"), Make("close", "PL"), Make("famous", "PL", popularity: 250)],
            setUp: r => r.Hours = c => c.Slug == "distant" ? 20 : 5));

    [Fact]
    public async Task One_country_does_not_fill_the_list()
    {
        var polish = Enumerable.Range(0, 20).Select(i => Make($"pl{i}", "PL", 200));
        var picked = await Pick([.. polish, Make("cz", "CZ", 50), Make("hu", "HU", 50)]);

        Assert.Equal(DestinationShortlist.MaxCities, picked.Length);
        Assert.Contains("cz", picked);
        Assert.Contains("hu", picked);
    }

    [Fact]
    public async Task Cities_far_over_budget_give_way_to_affordable_ones() =>
        Assert.DoesNotContain("pricey", await Pick(
            [Make("a", "PL"), Make("b", "PL"), Make("c", "PL"), Make("pricey", "PL", 250, daily: 9000)], budget: 10_000));

    [Fact]
    public async Task When_nothing_is_affordable_the_cheapest_cities_are_priced_anyway() =>
        Assert.Equal(["a", "b", "c"], await Pick(
            [Make("d", "PL", daily: 400), Make("c", "PL", daily: 300), Make("b", "PL", daily: 200), Make("a", "PL", daily: 100)], budget: 1));

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(null, 1)]
    public async Task Short_trips_do_not_go_far(int? nights, int expected) =>
        Assert.Equal(expected, (await Pick([Make("far", "PL")], nights: nights, setUp: r => r.Hours = _ => 28)).Length);

    [Fact]
    public async Task When_the_timetable_fails_distance_is_used_instead() =>
        Assert.Equal(["near", "far"], await Pick(
            [Make("far", "PL", longitude: 15), Make("near", "PL", longitude: 29)], setUp: r => r.Failing = true));

    [Fact]
    public void Real_catalog_has_estimates_for_every_country()
    {
        var data = Path.Combine(AppContext.BaseDirectory, "data");
        var catalog = CityCatalog.Load(Path.Combine(data, "cities.json"), Path.Combine(data, "destinations.json"));

        var destinations = catalog.Cities.Where(c => c.Destination is not null).ToList();
        Assert.True(destinations.Count >= 100);
        Assert.All(destinations, c =>
        {
            Assert.True(c.Popularity > 0, c.Slug);
            Assert.Contains(c.Country, catalog.Countries.Keys);
        });
    }
}
