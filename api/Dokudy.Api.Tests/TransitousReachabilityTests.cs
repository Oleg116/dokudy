using System.Net;
using System.Text;
using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;
using Dokudy.Api.Routing;
using Microsoft.Extensions.Caching.Memory;

namespace Dokudy.Api.Tests;

public class TransitousReachabilityTests
{
    private static readonly City Lviv = new("lviv", "Львів", "UA", 49.84, 23.99);

    private sealed class Stub(string reply, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler, IHttpClientFactory
    {
        public List<Uri> Requests { get; } = [];
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new("http://test/") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(reply, Encoding.UTF8, "application/json") });
        }
    }

    private static TransitousReachability Provider(Stub stub, Clock? clock = null)
    {
        City[] cities = [Lviv, new("krakow", "Краків", "PL", 50.07, 19.95, new("Krakow", 1, 1)), new("paris", "Париж", "FR", 48.86, 2.35, new("Paris", 1, 1))];
        return new(stub, new MemoryCache(new MemoryCacheOptions()), new CityCatalog(new(2026, 12, 21), FakeRoutes.Estimates, cities),
            clock ?? new Clock(new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero)));
    }

    private static Task<IReadOnlyDictionary<string, TimeSpan>> Get(TransitousReachability provider) =>
        provider.GetAsync(Lviv, new(2027, 1, 8), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Fastest_journey_is_used_and_cities_out_of_reach_are_left_out()
    {
        var stub = new Stub("""{"transit_durations":[[{"duration":36000,"transfers":0},{"duration":28800,"transfers":1}],[]]}""");
        var provider = Provider(stub);

        var reachable = await Get(provider);
        await Get(provider);

        Assert.Equal(("krakow", TimeSpan.FromHours(8)), (Assert.Single(reachable).Key, reachable["krakow"]));
        // Morning and evening departures, asked once.
        Assert.Equal(["05", "16"], stub.Requests.Select(r => Uri.UnescapeDataString(r.Query)
            .Split("one=49.84;23.99&many=50.07;19.95,48.86;2.35&time=2027-01-08T")[1][..2]));
    }

    [Fact]
    public async Task Late_today_one_question_is_enough()
    {
        var stub = new Stub("""{"transit_durations":[[],[]]}""");
        await Get(Provider(stub, new Clock(new(2027, 1, 8, 18, 0, 0, TimeSpan.Zero))));

        Assert.Contains("time=2027-01-08T18%3A00%3A00Z", Assert.Single(stub.Requests).Query);
    }

    [Theory]
    [InlineData("""{"transit_durations":[[]]}""", HttpStatusCode.OK)]
    [InlineData("""{"error":"too many"}""", HttpStatusCode.UnprocessableEntity)]
    public async Task Unusable_answer_is_a_source_error(string reply, HttpStatusCode status) =>
        await Assert.ThrowsAsync<SourceException>(() => Get(Provider(new Stub(reply, status))));
}
