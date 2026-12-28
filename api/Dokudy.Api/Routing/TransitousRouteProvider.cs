using System.Globalization;
using System.Text.Json;
using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Caching.Memory;

namespace Dokudy.Api.Routing;

/// <summary>
/// Real timetables from Transitous (https://transitous.org). Its public API is free for open-source,
/// non-commercial projects only; a commercial product needs its own MOTIS server.
/// </summary>
public sealed class TransitousRouteProvider(
    IHttpClientFactory http, IMemoryCache cache, CityCatalog catalog, IBorderDelayProvider borders, TimeProvider time) : IRouteProvider
{
    public const string HttpClientName = "transitous";

    /// <summary>Longest walk to the first and from the last stop. The default 15 minutes misses many bus stations.</summary>
    public const string MaxWalkSeconds = "1800";

    private const double RoadFactor = 1.2;
    private const double LocalMaxKm = 25;
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(12);
    /// <summary>Short, because today's departures keep leaving.</summary>
    public static readonly TimeSpan CacheTodayFor = TimeSpan.FromMinutes(15);
    public static readonly TimeOnly DayStart = new(7, 0);

    public async Task<Journey?> FindAsync(City from, City to, DateOnly date, bool arriveSameDay, DateTimeOffset? notBefore, CancellationToken ct) =>
        (await GetAllAsync(from, to, date, ct))
            .Where(r => notBefore is null || r.Departure >= notBefore)
            .MinBy(r => Score(r, date, arriveSameDay));

    private async Task<IReadOnlyList<Journey>> GetAllAsync(City from, City to, DateOnly date, CancellationToken ct)
    {
        var key = $"route:{from.Slug}:{to.Slug}:{date:yyyy-MM-dd}";
        if (cache.TryGetValue(key, out IReadOnlyList<Journey>? cached))
            return cached!;

        var start = KyivTime.NotBefore(date, DayStart, time);
        var routes = (await FetchAsync(from, to, start, ct))
            .Where(i => i.Legs.All(l => l.Mode != "AIRPLANE") && i.Legs.Any(l => l.Mode != "WALK"))
            // Without a time zone the local times would be wrong.
            .Where(i => i.Legs.All(l => IsKnownZone(l.From.Tz) && IsKnownZone(l.To.Tz)))
            .Select(i => ToRoute(i, from, to))
            // Transitous looks past the search window when it finds few routes.
            .Where(r => r.Departure >= start && DateOnly.FromDateTime(r.Departure.DateTime) == date)
            .ToList();

        for (var i = 0; i < routes.Count; i++)
            routes[i] = await AddBorderDelaysAsync(routes[i], ct);

        cache.Set(key, (IReadOnlyList<Journey>)routes, CacheTime(routes, date));
        return routes;
    }

    private async Task<Journey> AddBorderDelaysAsync(Journey route, CancellationToken ct)
    {
        var legs = route.Legs.ToArray();
        for (var i = 0; i < legs.Length; i++)
        {
            if (legs[i].CrossesBorder)
                legs[i] = legs[i] with { BorderDelay = await borders.GetAsync(legs[i], ct) };
        }
        return new Journey(legs);
    }

    /// <summary>Cached routes must not outlive the border statistics they contain.</summary>
    private TimeSpan CacheTime(IEnumerable<Journey> routes, DateOnly date)
    {
        var now = time.GetUtcNow();
        return routes.SelectMany(r => r.Legs)
            .Select(l => l.BorderDelay?.Statistics?.ValidUntil - now)
            .Where(t => t is not null)
            .Select(t => t!.Value > TimeSpan.Zero ? t.Value : TimeSpan.FromSeconds(1))
            .Append(date == KyivTime.Today(time) ? CacheTodayFor : CacheFor)
            .Min();
    }

    /// <summary>Likely travel time plus a penalty, in minutes, for what makes a journey worse.</summary>
    private static int Score(Journey route, DateOnly date, bool arriveSameDay) =>
        route.LikelyMinutes
        + route.Transfers * 40
        + (route.ConnectionAtRisk ? 180 : 0)
        + (arriveSameDay && DateOnly.FromDateTime(route.Arrival.DateTime) > date ? 600 : 0);

    private async Task<IReadOnlyList<Itinerary>> FetchAsync(City from, City to, DateTimeOffset start, CancellationToken ct)
    {
        var query = new QueryBuilder
        {
            { "fromPlace", Format(from.RoutePoint) },
            { "toPlace", Format(to.RoutePoint) },
            { "time", ToUtc(start) },
            { "maxPreTransitTime", MaxWalkSeconds },
            { "maxPostTransitTime", MaxWalkSeconds },
            { "searchWindow", "61200" },
            { "numItineraries", "10" },
            { "maxItineraries", "15" },
            { "detailedLegs", "false" }
        };

        try
        {
            using var client = http.CreateClient(HttpClientName);
            var plan = await client.GetFromJsonAsync<Plan>("api/v5/plan" + query.ToQueryString(), ct);
            return plan?.Itineraries ?? [];
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new SourceException($"Transitous returned no route {from.Slug}-{to.Slug}.", e);
        }
    }

    public static string ToUtc(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static string Format(GeoPoint p) => string.Create(CultureInfo.InvariantCulture, $"{p.Latitude},{p.Longitude}");

    private Journey ToRoute(Itinerary itinerary, City origin, City destination)
    {
        // The start and end points carry no time zone, so take it from the other end of the leg.
        var legs = itinerary.Legs.Select(l => ToLeg(l,
            l.From.Tz ?? l.To.Tz ?? KyivTime.Zone.Id,
            l.To.Tz ?? l.From.Tz ?? KyivTime.Zone.Id, origin, destination));

        return new Journey(legs.Where(l => l.Mode != LegMode.Walk || l.Arrival - l.Departure >= TimeSpan.FromMinutes(5)).ToList());
    }

    private Leg ToLeg(ApiLeg leg, string fromZone, string toZone, City origin, City destination)
    {
        var from = new Stop(leg.From.Name == "START" ? origin.Name : leg.From.Name, leg.From.Lat, leg.From.Lon, IsUkraine(fromZone));
        var to = new Stop(leg.To.Name == "END" ? destination.Name : leg.To.Name, leg.To.Lat, leg.To.Lon, IsUkraine(toZone));
        var km = Geo.DistanceKm(from.Latitude, from.Longitude, to.Latitude, to.Longitude) * RoadFactor;
        var mode = ToMode(leg.Mode, km, from.InUkraine != to.InUkraine);

        // Foreign feeds list Ukrainian trains under their own operator.
        var carrier = mode == LegMode.Train && from.InUkraine && to.InUkraine ? "Укрзалізниця" : leg.AgencyName;

        return new Leg(mode, leg.RouteShortName, carrier, from, to,
            ToLocal(leg.StartTime, fromZone), ToLocal(leg.EndTime, toZone),
            EstimateFare(mode, from.InUkraine, from.InUkraine != to.InUkraine, (decimal)km));
    }

    private decimal EstimateFare(LegMode mode, bool inUkraine, bool crossesBorder, decimal km)
    {
        if (mode == LegMode.Walk)
            return 0;

        var fares = catalog.Transport.Fares;
        var rate = crossesBorder ? fares.CrossBorder
            : mode == LegMode.Local ? inUkraine ? fares.LocalUkraine : fares.LocalAbroad
            : inUkraine ? fares.DomesticUkraine : fares.DomesticAbroad;
        return rate.Base + rate.PerKm * km;
    }

    private static LegMode ToMode(string mode, double km, bool crossesBorder) => mode switch
    {
        "WALK" => LegMode.Walk,
        "HIGHSPEED_RAIL" or "LONG_DISTANCE" or "NIGHT_RAIL" or "REGIONAL_RAIL" or "REGIONAL_FAST_RAIL" or "SUBURBAN" or "RAIL"
            when km > LocalMaxKm || crossesBorder => LegMode.Train,
        "COACH" or "BUS" when km > LocalMaxKm => LegMode.Bus,
        _ => LegMode.Local
    };

    private static bool IsKnownZone(string? zone) => zone is null || TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _);

    private static bool IsUkraine(string zone) => zone is "Europe/Kyiv" or "Europe/Kiev" or "Europe/Uzhgorod" or "Europe/Zaporozhye";

    private static DateTimeOffset ToLocal(DateTimeOffset time, string zone) =>
        TimeZoneInfo.ConvertTime(time, TimeZoneInfo.FindSystemTimeZoneById(zone));

    private sealed record Plan(IReadOnlyList<Itinerary>? Itineraries);
    private sealed record Itinerary(IReadOnlyList<ApiLeg> Legs);
    private sealed record ApiLeg(
        string Mode, ApiStop From, ApiStop To, DateTimeOffset StartTime, DateTimeOffset EndTime,
        string? RouteShortName, string? AgencyName);
    private sealed record ApiStop(string Name, double Lat, double Lon, string? Tz);
}
