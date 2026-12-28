using System.Net;
using System.Text;
using System.Text.Json;
using Dokudy.Api.Catalog;
using Dokudy.Api.Routing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dokudy.Api.Tests;

public class NakordoniBorderDelayProviderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly Stop Lviv = new("Lviv", 49.84, 23.99, true);
    private static readonly Stop Krakow = new("Krakow", 50.07, 19.95, false);
    private static readonly BorderDelay Estimate = new(180, 600);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private sealed class Stub : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Requests { get; } = [];
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;
        public decimal?[] Typical { get; init; } = Hours(10);
        public decimal?[] High { get; init; } = Hours(20);
        public DateTimeOffset GeneratedAt { get; init; } = Now.AddHours(-4);

        public static decimal?[] Hours(decimal? value) => Enumerable.Repeat(value, 24).ToArray();

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new("http://test/api/") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!.PathAndQuery);
            // Queue counts arrive both as strings and as numbers.
            var body = request.RequestUri.AbsolutePath.EndsWith("queue")
                ? """{"ok":true,"data":[{"time":1,"avg_cars":"1.00","wait_time":999},{"time":3,"avg_cars":0,"wait_time":15},{"time":2,"avg_cars":"2.00","wait_time":60}]}"""
                : JsonSerializer.Serialize(new
                {
                    ok = true,
                    data = new
                    {
                        tz = "Europe/Kyiv", generated_at = GeneratedAt.ToUnixTimeSeconds(),
                        matrix = Enumerable.Repeat(Typical, 7), hi = Enumerable.Repeat(High, 7)
                    }
                });
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static NakordoniBorderDelayProvider Provider(Stub stub, Clock? clock = null)
    {
        clock ??= new Clock(Now);
        return new(stub, new MemoryCache(new MemoryCacheOptions { Clock = new CacheClock(clock) }),
            new CityCatalog(new(2026, 12, 21), FakeRoutes.Estimates, []), clock,
            NullLogger<NakordoniBorderDelayProvider>.Instance);
    }

    private sealed class CacheClock(Clock clock) : Microsoft.Extensions.Internal.ISystemClock
    {
        public DateTimeOffset UtcNow => clock.Current;
    }

    /// <summary>About 5.5 hours of driving, so an eight-hour timetable allows for some 2.5 hours at the border.</summary>
    private static Leg Bus(double hours = 5, bool back = false, LegMode mode = LegMode.Bus)
    {
        var departure = new DateTimeOffset(2027, 1, 8, 8, 0, 0, TimeSpan.FromHours(2));
        return new(mode, null, null, back ? Krakow : Lviv, back ? Lviv : Krakow, departure, departure.AddHours(hours), 0);
    }

    private static Task<BorderDelay> Get(NakordoniBorderDelayProvider provider, Leg leg) =>
        provider.GetAsync(leg, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Delay_is_the_usual_queue_times_the_latest_minutes_per_bus()
    {
        var delay = await Get(Provider(new Stub()), Bus());

        // 60 minutes for 2 buses: 10 buses wait 300 minutes, 20 wait 600.
        Assert.Equal((300, 600), (delay.LikelyMinutes, delay.WorstMinutes));
        Assert.Equal(new BorderStatistics("Краківець", Now.AddHours(-4), Now.AddHours(20)), delay.Statistics);
    }

    [Fact]
    public async Task Waiting_already_in_the_timetable_is_not_counted_twice()
    {
        var delay = await Get(Provider(new Stub()), Bus(hours: 8));

        Assert.InRange(delay.LikelyMinutes, 120, 180);
        Assert.Equal(300, delay.WorstMinutes - delay.LikelyMinutes);
    }

    [Fact]
    public async Task Bus_that_does_not_pass_a_known_crossing_keeps_the_estimate()
    {
        var stub = new Stub();
        var toMoldova = Bus() with { From = new("Kyiv", 50.44, 30.49, true), To = new("Chisinau", 47.01, 28.86, false) };

        Assert.Null((await Get(Provider(stub), toMoldova)).Statistics);
        Assert.Empty(stub.Requests);
    }

    [Fact]
    public async Task Direction_decides_the_checkpoint()
    {
        var stub = new Stub();
        var provider = Provider(stub);
        await Get(provider, Bus());
        await Get(provider, Bus(back: true));

        Assert.Equal(["/api/day-stats?ppid=exit", "/api/queue?ppid=exit", "/api/day-stats?ppid=entry", "/api/queue?ppid=entry"], stub.Requests);
    }

    [Fact]
    public async Task Empty_road_still_keeps_the_usual_delay_as_the_worst_case()
    {
        var delay = await Get(Provider(new Stub { Typical = Stub.Hours(0), High = Stub.Hours(0) }), Bus());
        Assert.Equal((0, Estimate.LikelyMinutes), (delay.LikelyMinutes, delay.WorstMinutes));
    }

    [Fact]
    public async Task Sparse_statistics_fall_back_to_the_estimate()
    {
        var sparse = Stub.Hours(null);
        sparse[9] = 0;
        Assert.Equal(Estimate, await Get(Provider(new Stub { Typical = sparse }), Bus()));
    }

    [Fact]
    public async Task Failure_falls_back_to_the_estimate() =>
        Assert.Equal(Estimate, await Get(Provider(new Stub { Status = HttpStatusCode.Forbidden }), Bus()));

    [Fact]
    public async Task Trains_keep_the_estimate_without_a_request()
    {
        var stub = new Stub();
        Assert.Equal(new BorderDelay(60, 180), await Get(Provider(stub), Bus(mode: LegMode.Train)));
        Assert.Empty(stub.Requests);
    }

    [Fact]
    public async Task Statistics_are_cached_but_not_beyond_24_hours_of_age()
    {
        var stub = new Stub();
        var clock = new Clock(Now);
        var provider = Provider(stub, clock);

        await Get(provider, Bus());
        clock.Current = Now.AddHours(19);
        await Get(provider, Bus());
        Assert.Equal(2, stub.Requests.Count);

        clock.Current = Now.AddHours(21);
        Assert.Equal(Estimate, await Get(provider, Bus()));
        Assert.Equal(4, stub.Requests.Count);
    }
}
