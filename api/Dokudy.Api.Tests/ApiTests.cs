using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokudy.Api.Events;
using Dokudy.Api.Pricing;
using Dokudy.Api.Routing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Dokudy.Api.Tests;

public sealed class ApiTests : IDisposable
{
    private sealed class FakeEvents : IEventStore
    {
        public List<AppEvent> Saved { get; } = [];
        public bool Broken { get; set; }

        public Task SaveAsync(AppEvent appEvent, CancellationToken ct = default)
        {
            if (Broken) throw new IOException("disk full");
            Saved.Add(appEvent);
            return Task.CompletedTask;
        }
    }

    private readonly FakeEvents _events = new();
    private readonly FakeStays _stays = new();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public ApiTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .UseEnvironment("Development")
            .UseSetting("LITEAPI_KEY", "test")
            .UseSetting("NAKORDONI_KEY", "test")
            .ConfigureTestServices(s => s.AddSingleton<IEventStore>(_events).AddSingleton<IStayPriceProvider>(_stays).AddSingleton<IRouteProvider>(new FakeRoutes())
                .AddSingleton<IReachabilityProvider, FakeReachability>()));
        _client = _factory.CreateClient();
    }

    public void Dispose() => _factory.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<HttpResponseMessage> Post(string url, object body) => _client.PostAsJsonAsync(url, body, Ct);

    [Fact]
    public async Task Search_returns_trips_within_budget_and_records_anonymous_event()
    {
        var response = await Post("/api/trips/search", new { budget = 17_000, origin = "kyiv", people = 2, nights = 3 });
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var trips = json.GetProperty("trips").EnumerateArray().ToList();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEmpty(trips);
        Assert.All(trips, t => Assert.True(t.GetProperty("total").GetInt32() <= 17_000));
        var breakdown = trips[0].GetProperty("breakdown");
        Assert.Equal("sandbox", breakdown.GetProperty("stay").GetProperty("priceType").GetString());
        Assert.Equal("estimate", breakdown.GetProperty("transport").GetProperty("priceType").GetString());
        Assert.Equal("train", trips[0].GetProperty("outbound").GetProperty("legs")[0].GetProperty("mode").GetString());

        var saved = Assert.Single(_events.Saved);
        Assert.Equal((EventType.Search, 15_000, trips.Count), (saved.Type, saved.BudgetFrom, saved.Results));
    }

    [Fact]
    public async Task Search_without_any_prices_is_503_not_an_empty_list()
    {
        _stays.Failing = _ => true;
        var response = await Post("/api/trips/search", new { budget = 20_000, origin = "kyiv" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Empty(_events.Saved);
    }

    [Fact]
    public async Task Search_works_when_statistics_fail()
    {
        _events.Broken = true;
        var response = await Post("/api/trips/search", new { budget = 20_000, origin = "kyiv" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public static TheoryData<string, string> InvalidSearches => new()
    {
        { """{"budget":0,"origin":"kyiv"}""", "budget" },
        { """{"budget":9000,"origin":"atlantis"}""", "origin" },
        { """{"budget":9000,"origin":"krakow"}""", "origin" },
        { """{"budget":9000,"origin":"kyiv","destination":"atlantis"}""", "destination" },
        { """{"budget":9000,"origin":"kyiv","destination":"poltava"}""", "destination" },
        { """{"budget":9000,"origin":"kyiv","destination":"kyiv"}""", "destination" },
        { """{"budget":9000,"origin":"kyiv","people":9}""", "people" },
        { """{"budget":9000,"origin":"kyiv","nights":0}""", "nights" },
        { """{"budget":9000,"origin":"kyiv","checkIn":"2020-01-01"}""", "checkIn" },
        { """{"budget":9000,"origin":"kyiv","checkOut":"2099-01-05"}""", "checkOut" },
        { """{"budget":9000,"origin":"kyiv","checkIn":"2099-01-05","checkOut":"2099-01-05"}""", "checkOut" },
        { """{"budget":9000,"origin":"kyiv","checkIn":"2099-01-05","checkOut":"2099-01-08","nights":5}""", "nights" }
    };

    [Theory]
    [MemberData(nameof(InvalidSearches))]
    public async Task Invalid_search_names_the_field(string body, string field)
    {
        var response = await _client.PostAsync("/api/trips/search",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"), Ct);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(field, Assert.Single(json.GetProperty("errors").EnumerateObject()).Name);
        Assert.Empty(_events.Saved);
    }

    [Fact]
    public async Task Booking_click_requires_a_destination()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await Post("/api/events", new { type = "bookingClick", city = "lviv" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/events", new { type = "bookingClick" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/events", new { type = "bookingClick", city = "kharkiv" })).StatusCode);
        Assert.Equal("lviv", Assert.Single(_events.Saved).City);
    }

    [Fact]
    public async Task Swagger_ui_and_document_are_served()
    {
        Assert.Contains("swagger-ui", await _client.GetStringAsync("/swagger/index.html", Ct));
        var document = await _client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", Ct);
        Assert.Equal(["/api/destinations", "/api/events", "/api/origins", "/api/trips/search"],
            document.GetProperty("paths").EnumerateObject().Select(p => p.Name).Order());

        // Angular types are generated from this document, so a number must be described as a number.
        var budget = document.GetProperty("components").GetProperty("schemas").GetProperty("TripSearchRequest")
            .GetProperty("properties").GetProperty("budget");
        Assert.Equal("integer", budget.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Too_many_requests_are_rejected()
    {
        for (var i = 0; i < 60; i++)
            Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/api/origins", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _client.GetAsync("/api/origins", Ct)).StatusCode);
    }

    [Fact]
    public async Task Sqlite_store_persists_events()
    {
        var folder = Directory.CreateTempSubdirectory("dokudy-");
        try
        {
            var path = Path.Combine(folder.FullName, "events.db");
            await new SqliteEventStore(path).SaveAsync(new(EventType.BookingClick, City: "lviv"), Ct);

            await using var connection = new SqliteConnection($"Data Source={path}");
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT type || ':' || city FROM events";
            Assert.Equal("BookingClick:lviv", await command.ExecuteScalarAsync(Ct));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            folder.Delete(recursive: true);
        }
    }
}
