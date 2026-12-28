using System.Net;
using System.Text;
using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;
using Dokudy.Api.Routing;
using Microsoft.Extensions.Caching.Memory;

namespace Dokudy.Api.Tests;

public class TransitousRouteProviderTests
{
    private static readonly City Lviv = new("lviv", "Львів", "UA", 49.84, 23.99);
    private static readonly City Krakow = new("krakow", "Краків", "PL", 50.07, 19.95);

    private const string Lv = """{"name":"Lviv","lat":49.84,"lon":23.99,"tz":"Europe/Kyiv"}""";
    private const string Pm = """{"name":"Przemysl","lat":49.78,"lon":22.78,"tz":"Europe/Warsaw"}""";
    private const string Kr = """{"name":"Krakow","lat":50.07,"lon":19.95,"tz":"Europe/Warsaw"}""";
    private const string End = """{"name":"END","lat":50.06,"lon":19.95}""";

    private sealed class Stub(string reply, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Requests { get; } = [];
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new("http://test/") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!.Query);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(reply, Encoding.UTF8, "application/json") });
        }
    }

    /// <param name="start">UTC time, HH:mm, or dd HH:mm for a later day.</param>
    private static string Leg(string mode, string from, string to, string start, string end)
    {
        static string Time(string t) => t.Length == 5 ? $"2027-01-08T{t}:00Z" : $"2027-01-{t[..2]}T{t[3..]}:00Z";
        return $$"""{"mode":"{{mode}}","from":{{from}},"to":{{to}},"startTime":"{{Time(start)}}","endTime":"{{Time(end)}}","agencyName":"Feed"}""";
    }

    private static string Plan(params string[][] itineraries) =>
        $$"""{"itineraries":[{{string.Join(',', itineraries.Select(l => $$"""{"legs":[{{string.Join(',', l)}}]}"""))}}]}""";

    private static Task<Journey?> Find(Stub stub, TransitousRouteProvider? provider = null) =>
        (provider ?? Provider(stub)).FindAsync(Lviv, Krakow, new(2027, 1, 8), true, null, TestContext.Current.CancellationToken);

    private static readonly CityCatalog Catalog = new(new(2026, 12, 21), FakeRoutes.Estimates, [Lviv, Krakow]);

    private static TransitousRouteProvider Provider(Stub stub, Clock? clock = null) => new(stub, new MemoryCache(new MemoryCacheOptions()),
        Catalog, new EstimatedBorderDelayProvider(Catalog), clock ?? new Clock(new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero)));

    [Fact]
    public async Task Short_ride_on_a_city_train_is_local_transport()
    {
        const string nearKr = """{"name":"Plaszow","lat":50.03,"lon":19.98,"tz":"Europe/Warsaw"}""";
        var journey = await Find(new Stub(Plan([
            Leg("LONG_DISTANCE", Lv, nearKr, "08:00", "14:00"),
            Leg("SUBURBAN", nearKr, Kr, "14:10", "14:14")])));

        Assert.Equal([LegMode.Train, LegMode.Local], journey!.Legs.Select(l => l.Mode));
        Assert.Equal(70, journey.Legs[1].FarePerPerson);
    }

    [Fact]
    public async Task Departures_before_the_wanted_time_are_skipped_without_asking_again()
    {
        var stub = new Stub(Plan(
            [Leg("LONG_DISTANCE", Lv, Kr, "08:00", "12:00")],
            [Leg("LONG_DISTANCE", Lv, Kr, "14:00", "20:00")]));
        var provider = Provider(stub);
        await Find(stub, provider);

        var later = await provider.FindAsync(Lviv, Krakow, new(2027, 1, 8), true,
            new DateTimeOffset(2027, 1, 8, 10, 0, 0, TimeSpan.Zero), TestContext.Current.CancellationToken);

        Assert.Equal(14, later!.Departure.UtcDateTime.Hour);
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task Route_with_an_unknown_time_zone_is_skipped()
    {
        const string odd = """{"name":"Odd","lat":49.9,"lon":22,"tz":"Mars/Olympus"}""";
        var journey = await Find(new Stub(Plan(
            [Leg("LONG_DISTANCE", Lv, odd, "08:00", "09:00"), Leg("LONG_DISTANCE", odd, Kr, "09:10", "10:00")],
            [Leg("LONG_DISTANCE", Lv, Kr, "10:00", "18:00")])));

        Assert.Equal(10, Assert.Single(journey!.Legs).Departure.UtcDateTime.Hour);
    }

    [Fact]
    public async Task Departures_already_gone_today_are_not_offered()
    {
        var stub = new Stub(Plan(
            [Leg("LONG_DISTANCE", Lv, Kr, "08:00", "12:00")],
            [Leg("LONG_DISTANCE", Lv, Kr, "14:00", "20:00")]));
        var clock = new Clock(new(2027, 1, 8, 9, 0, 0, TimeSpan.Zero));

        var journey = await Find(stub, Provider(stub, clock));

        Assert.Equal(14, journey!.Departure.UtcDateTime.Hour);
        Assert.Contains("time=2027-01-08T09%3A00%3A00Z", Assert.Single(stub.Requests));
    }

    [Fact]
    public async Task Legs_carry_local_times_border_and_fares()
    {
        var journey = await Find(new Stub(Plan([
            Leg("LONG_DISTANCE", Lv, Pm, "08:00", "11:00"),
            Leg("LONG_DISTANCE", Pm, Kr, "13:00", "15:30"),
            Leg("WALK", Kr, End, "15:30", "15:37")])));

        Assert.Equal([LegMode.Train, LegMode.Train, LegMode.Walk], journey!.Legs.Select(l => l.Mode));
        Assert.Equal("2027-01-08 10:00 +02:00", journey.Departure.ToString("yyyy-MM-dd HH:mm zzz"));
        Assert.Equal("2027-01-08 16:37 +01:00", journey.Arrival.ToString("yyyy-MM-dd HH:mm zzz"));
        Assert.Equal(457, journey.ScheduledMinutes);
        Assert.Equal("Краків", journey.Legs[^1].To.Name);

        Assert.Equal(new BorderDelay(60, 180), journey.Legs[0].BorderDelay);
        Assert.Null(journey.Legs[1].BorderDelay);
        // Cross-border: 300 + 3 per km. Within Poland: 100 + 2 per km.
        Assert.InRange(journey.Legs[0].FarePerPerson, 600, 630);
        Assert.InRange(journey.Legs[1].FarePerPerson, 580, 610);
        Assert.Equal(0, journey.Legs[2].FarePerPerson);
    }

    [Fact]
    public async Task Bus_across_the_border_gets_the_bus_delay() =>
        Assert.Equal(new BorderDelay(180, 600),
            (await Find(new Stub(Plan([Leg("COACH", Lv, Kr, "08:00", "16:00")]))))!.Legs[0].BorderDelay);

    [Fact]
    public async Task Safe_connection_beats_a_slightly_faster_risky_one()
    {
        var journey = await Find(new Stub(Plan(
            [Leg("LONG_DISTANCE", Lv, Pm, "08:00", "11:00"), Leg("LONG_DISTANCE", Pm, Kr, "11:15", "13:45")],
            [Leg("LONG_DISTANCE", Lv, Pm, "09:00", "12:00"), Leg("LONG_DISTANCE", Pm, Kr, "13:30", "16:00")])));

        Assert.False(journey!.ConnectionAtRisk);
        Assert.Equal(11, journey.Departure.Hour);
    }

    [Fact]
    public async Task Same_day_arrival_beats_a_faster_overnight_trip()
    {
        var journey = await Find(new Stub(Plan(
            [Leg("COACH", Lv, Kr, "20:00", "09 02:00")],
            [Leg("COACH", Lv, Kr, "08:00", "17:00")])));

        Assert.Equal(8, journey!.Arrival.Day);
    }

    [Fact]
    public async Task Departure_on_the_next_day_is_not_offered()
    {
        var journey = await Find(new Stub(Plan(
            [Leg("COACH", Lv, Kr, "09 02:00", "09 07:00")],
            [Leg("COACH", Lv, Kr, "18:00", "09 04:00")])));

        Assert.Equal(8, journey!.Departure.Day);
    }

    [Fact]
    public async Task No_route_is_null_and_is_cached()
    {
        var stub = new Stub("""{"itineraries":[]}""");
        var provider = Provider(stub);

        Assert.Null(await Find(stub, provider));
        Assert.Null(await Find(stub, provider));
        Assert.Contains("time=2027-01-08T05%3A00%3A00Z", Assert.Single(stub.Requests));
    }

    [Fact]
    public async Task Failure_is_reported() =>
        await Assert.ThrowsAsync<SourceException>(() => Find(new Stub("{}", HttpStatusCode.BadGateway)));
}
