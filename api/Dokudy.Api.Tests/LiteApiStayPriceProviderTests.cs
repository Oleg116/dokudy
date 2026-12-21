using System.Net;
using System.Text;
using System.Text.Json;
using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;
using Microsoft.Extensions.Caching.Memory;

namespace Dokudy.Api.Tests;

public class LiteApiStayPriceProviderTests
{
    private const string Rates = """
        {"sandbox":true,
         "hotels":[{"id":"a","name":"First"},{"id":"b","name":"Second"}],
         "data":[
          {"hotelId":"a","roomTypes":[{"offerRetailRate":{"amount":100,"currency":"EUR"},
            "rates":[{"retailRate":{"taxesAndFees":[{"included":false,"amount":15,"currency":"EUR"}]}}]}]},
          {"hotelId":"b","roomTypes":[{"offerRetailRate":{"amount":110,"currency":"EUR"},
            "rates":[{"retailRate":{"taxesAndFees":[{"included":true,"amount":20,"currency":"EUR"}]}}]}]}]}
        """;
    private const string LimitExceeded = """{"error":{"code":4290,"message":"limit"}}""";
    private static readonly City Lviv = new("lviv", "Львів", "UA", 49.8, 24, new("Lviv", 1, 0, 8000));

    private sealed class Stub(params string[] liteApiReplies) : HttpMessageHandler, IHttpClientFactory
    {
        private readonly Queue<string> _replies = new(liteApiReplies);
        public List<JsonElement> Requests { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new("http://test/") };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string reply;
            if (request.RequestUri!.AbsolutePath.StartsWith("/NBU"))
            {
                reply = """[{"cc":"EUR","rate":50.0}]""";
            }
            else
            {
                Requests.Add(JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(ct)));
                reply = _replies.Dequeue();
            }
            return new(HttpStatusCode.OK) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
        }
    }

    private static Task<StayQuote?> Get(LiteApiStayPriceProvider provider, int people = 2) =>
        provider.GetCheapestAsync(Lviv, people, new(2027, 1, 30), 3, TestContext.Current.CancellationToken);

    private static LiteApiStayPriceProvider Provider(Stub stub)
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        return new(stub, new NbuExchangeRates(stub, cache), cache, TimeProvider.System);
    }

    [Fact]
    public async Task Cheapest_offer_counts_taxes_paid_on_top_and_is_converted_to_hryvnia()
    {
        var quote = await Get(Provider(new Stub(Rates)));

        // 100 plus 15 tax on top costs more than 110 with tax included.
        Assert.Equal(("Second", 5500m, PriceType.Sandbox), (quote!.Hotel, quote.Amount, quote.Type));
    }

    [Fact]
    public async Task Request_splits_people_into_rooms_and_carries_dates()
    {
        var stub = new Stub(Rates);
        await Get(Provider(stub), people: 3);

        var request = Assert.Single(stub.Requests);
        Assert.Equal([2, 1], request.GetProperty("occupancies").EnumerateArray().Select(o => o.GetProperty("adults").GetInt32()));
        Assert.Equal("2027-01-30", request.GetProperty("checkin").GetString());
        Assert.Equal("2027-02-02", request.GetProperty("checkout").GetString());
    }

    [Fact]
    public async Task No_availability_is_null_and_is_cached()
    {
        var stub = new Stub("""{"error":{"code":2001,"message":"no availability found"}}""");
        var provider = Provider(stub);

        Assert.Null(await Get(provider));
        Assert.Null(await Get(provider));
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task Rate_limit_is_retried() =>
        Assert.NotNull(await Get(Provider(new Stub(LimitExceeded, Rates))));

    [Theory]
    [InlineData("""{"error":{"code":5000,"message":"boom"}}""")]
    [InlineData("{broken")]
    public async Task Failure_is_reported_and_not_cached(string reply)
    {
        var provider = Provider(new Stub(reply, Rates));

        await Assert.ThrowsAsync<PriceSourceException>(() => Get(provider));
        Assert.NotNull(await Get(provider));
    }
}
