using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Dokudy.Api;
using Dokudy.Api.Catalog;
using Dokudy.Api.Events;
using Dokudy.Api.Pricing;
using Dokudy.Api.Routing;
using Dokudy.Api.Trips;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.AddDotEnv();

var liteApiKey = builder.Configuration["LITEAPI_KEY"];
if (string.IsNullOrWhiteSpace(liteApiKey))
    throw new InvalidOperationException("LITEAPI_KEY is missing. Add it to .env in the repository root.");

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
    // Numbers only as numbers; otherwise OpenAPI describes them as "integer or string".
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(o => o.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "Dokudy API";
    document.Info.Description = "Where a budget can take you, and what the total is made of. Timetables: https://transitous.org/sources";
    return Task.CompletedTask;
}));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(CityCatalog.Load(
    Path.Combine(AppContext.BaseDirectory, "data", "cities.json"),
    Path.Combine(AppContext.BaseDirectory, "data", "destinations.json")));
builder.Services.AddMemoryCache();

// Includes the time in the queue; ThrottlingHandler limits the request itself.
var queueTimeout = TimeSpan.FromMinutes(3);

var liteApiLimiter = ThrottlingHandler.CreateLimiter(builder.Configuration.GetValue("LiteApi:RequestsPerSecond", 3));
builder.Services.AddHttpClient(LiteApiStayPriceProvider.HttpClientName, c =>
    {
        c.BaseAddress = new Uri("https://api.liteapi.travel/");
        c.DefaultRequestHeaders.Add("X-API-Key", liteApiKey);
        c.Timeout = queueTimeout;
    })
    .AddHttpMessageHandler(() => new ThrottlingHandler(liteApiLimiter));

// Transitous answers about ten requests at once, then one every three seconds, so parallel requests gain nothing.
var transitousLimiter = ThrottlingHandler.CreateQueue();
builder.Services.AddHttpClient(TransitousRouteProvider.HttpClientName, c =>
    {
        c.BaseAddress = new Uri("https://api.transitous.org/");
        c.DefaultRequestHeaders.UserAgent.ParseAdd(builder.Configuration["Transitous:UserAgent"] ?? "trip-budget-prototype/0.1");
        c.Timeout = queueTimeout;
    })
    .AddHttpMessageHandler(() => new ThrottlingHandler(transitousLimiter));

builder.Services.AddHttpClient(NbuExchangeRates.HttpClientName, c =>
{
    c.BaseAddress = new Uri("https://bank.gov.ua/");
    c.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddSingleton<NbuExchangeRates>();
builder.Services.AddSingleton<IStayPriceProvider, LiteApiStayPriceProvider>();

var nakordoniKey = builder.Configuration["NAKORDONI_KEY"];
var nakordoniLimiter = ThrottlingHandler.CreateLimiter(builder.Configuration.GetValue("Nakordoni:RequestsPerSecond", 1));
builder.Services.AddHttpClient(NakordoniBorderDelayProvider.HttpClientName, c =>
    {
        c.BaseAddress = new Uri("https://nakordoni.eu/api/v1/data/");
        c.DefaultRequestHeaders.Authorization = new("Bearer", nakordoniKey);
        c.DefaultRequestHeaders.UserAgent.ParseAdd("trip-budget-prototype/0.1");
        c.Timeout = queueTimeout;
    })
    .AddHttpMessageHandler(() => new ThrottlingHandler(nakordoniLimiter));
// The key is optional: without it border delays are estimates.
if (string.IsNullOrWhiteSpace(nakordoniKey))
    builder.Services.AddSingleton<IBorderDelayProvider, EstimatedBorderDelayProvider>();
else
    builder.Services.AddSingleton<IBorderDelayProvider, NakordoniBorderDelayProvider>();
builder.Services.AddSingleton<IRouteProvider, TransitousRouteProvider>();
builder.Services.AddSingleton<IReachabilityProvider, TransitousReachability>();
builder.Services.AddSingleton<DestinationShortlist>();
builder.Services.AddSingleton<TripPlanner>();
builder.Services.AddSingleton<IEventStore>(services => new SqliteEventStore(Path.Combine(
    builder.Environment.ContentRootPath,
    services.GetRequiredService<IConfiguration>()["Events:DatabasePath"] ?? "App_Data/events.db")));

// Set only behind a proxy that overwrites this header; otherwise clients could forge it.
var clientIpHeader = builder.Configuration["ClientIpHeader"];
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("per-client", context => RateLimitPartition.GetFixedWindowLimiter(
        (string.IsNullOrEmpty(clientIpHeader) ? null : context.Request.Headers[clientIpHeader].FirstOrDefault())
            ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
// The Docker image puts the built frontend in wwwroot; in development "ng serve" hosts it.
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "Dokudy API");
        o.DocumentTitle = "Dokudy API";
    });
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

var api = app.MapGroup("/api").RequireRateLimiting("per-client").ProducesProblem(StatusCodes.Status429TooManyRequests);

api.MapGet("/origins", (CityCatalog catalog) => catalog.Cities.Where(c => c.OriginAllowed).Select(c => new Origin(c.Slug, c.Name)))
    .WithTags("Trips")
    .WithName("GetOrigins")
    .WithSummary("Cities a trip can start from");

api.MapGet("/destinations", (CityCatalog catalog) => catalog.Cities
        .Where(c => c.Destination is not null)
        .OrderByDescending(c => c.Popularity)
        .Select(c => new Destination(c.Slug, c.Name, c.Country)))
    .WithTags("Trips")
    .WithName("GetDestinations")
    .WithSummary("Cities that can be searched for, best known first");

api.MapPost("/trips/search", async (
        TripSearchRequest request,
        [FromHeader(Name = "X-Session-Id"), Description("Random session ID for anonymous statistics.")] Guid? sessionId,
        CityCatalog catalog, TripPlanner planner, IEventStore events, TimeProvider time, ILogger<Program> logger,
        CancellationToken ct) =>
    {
        var (query, errors) = TripSearchValidator.Validate(request, catalog, KyivTime.Today(time));
        if (query is null)
            return Results.ValidationProblem(errors);

        TripSearchResponse response;
        try
        {
            response = await planner.SearchAsync(query, ct);
        }
        catch (NoTimetableException)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["checkIn"] = ["На ці дати ще немає розкладу. Оберіть ближчу дату."]
            });
        }
        catch (SourceException e)
        {
            logger.LogError(e, "Search failed: no source responded");
            return Results.Problem("Не вдалося отримати ціни. Спробуйте за кілька хвилин.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        try
        {
            await events.SaveAsync(new AppEvent(EventType.Search, sessionId, Origin: query.Origin.Slug,
                BudgetFrom: query.Budget / 5000 * 5000, People: query.People, Nights: query.Nights,
                Results: response.Trips.Count), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Statistics must not break search.
            logger.LogError(e, "Failed to save the search event");
        }

        return Results.Ok(response);
    })
    .WithTags("Trips")
    .WithName("SearchTrips")
    .WithSummary("Find trips within a budget")
    .AddOpenApiOperationTransformer((operation, _, _) =>
    {
        if (operation.RequestBody?.Content?["application/json"] is { } body)
            body.Example = JsonNode.Parse("""{ "budget": 25000, "origin": "lviv", "people": 2, "nights": 3 }""");
        return Task.CompletedTask;
    })
    .Produces<TripSearchResponse>()
    .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
    .ProducesValidationProblem();

api.MapPost("/events", async (TrackEventRequest request, CityCatalog catalog, IEventStore events, CancellationToken ct) =>
    {
        var city = request.City is null ? null : catalog.Find(request.City);
        if (request.Type == ClientEventType.BookingClick && city?.Destination is null)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["city"] = ["Для bookingClick потрібне місто поїздки."] });

        var type = request.Type == ClientEventType.BookingClick ? EventType.BookingClick : EventType.Visit;
        await events.SaveAsync(new AppEvent(type, request.SessionId, city?.Slug), ct);
        return Results.NoContent();
    })
    .WithTags("Statistics")
    .WithName("TrackEvent")
    .WithSummary("Record an anonymous event")
    .WithDescription("Searches are recorded by the server; send only visits and Booking clicks here.")
    .Produces(StatusCodes.Status204NoContent)
    .ProducesValidationProblem();

app.Run();

public sealed record Origin(string Slug, string Name);

/// <param name="Country">ISO 3166 country code.</param>
public sealed record Destination(string Slug, string Name, string Country);

public enum ClientEventType { Visit, BookingClick }

public sealed record TrackEventRequest
{
    public required ClientEventType Type { get; init; }

    [Description("City slug, required for bookingClick.")]
    public string? City { get; init; }

    [Description("Random session ID.")]
    public Guid? SessionId { get; init; }
}
