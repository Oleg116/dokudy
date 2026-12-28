using System.Globalization;
using System.Text.Json;
using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Caching.Memory;

namespace Dokudy.Api.Routing;

public interface IReachabilityProvider
{
    /// <summary>
    /// Cities that can be reached from the origin on the given day, by slug, with an approximate travel time.
    /// Cities out of reach are left out.
    /// </summary>
    /// <exception cref="SourceException">The timetable source failed.</exception>
    Task<IReadOnlyDictionary<string, TimeSpan>> GetAsync(City origin, DateOnly date, CancellationToken ct);
}

/// <summary>Asks Transitous about every city at once, which takes seconds instead of a request per city.</summary>
public sealed class TransitousReachability(IHttpClientFactory http, IMemoryCache cache, CityCatalog catalog, TimeProvider time) : IReachabilityProvider
{
    /// <summary>The server rejects longer lists.</summary>
    private const int MaxCitiesPerRequest = 128;
    private static readonly TimeSpan MaxTravelTime = TimeSpan.FromHours(24);
    /// <summary>The answer includes waiting for the first departure, so night trains need a start of their own.</summary>
    private static readonly TimeOnly[] Departures = [TransitousRouteProvider.DayStart, new(18, 0)];
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(12);

    public async Task<IReadOnlyDictionary<string, TimeSpan>> GetAsync(City origin, DateOnly date, CancellationToken ct)
    {
        var key = $"reach:{origin.Slug}:{date:yyyy-MM-dd}";
        if (cache.TryGetValue(key, out IReadOnlyDictionary<string, TimeSpan>? cached))
            return cached!;

        var destinations = catalog.Cities.Where(c => c.Destination is not null && c.Slug != origin.Slug);
        // Later today both departures can turn into "now".
        var starts = Departures.Select(at => KyivTime.NotBefore(date, at, time)).Distinct().ToList();
        var answers = await Task.WhenAll(destinations.Chunk(MaxCitiesPerRequest)
            .SelectMany(c => starts.Select(start => FetchAsync(origin, c, start, ct))));
        var reachable = answers.SelectMany(a => a).GroupBy(r => r.Slug).ToDictionary(g => g.Key, g => g.Min(r => r.Time));

        cache.Set(key, (IReadOnlyDictionary<string, TimeSpan>)reachable,
            date == KyivTime.Today(time) ? TransitousRouteProvider.CacheTodayFor : CacheFor);
        return reachable;
    }

    private async Task<IEnumerable<(string Slug, TimeSpan Time)>> FetchAsync(City origin, City[] cities, DateTimeOffset start, CancellationToken ct)
    {
        var query = new QueryBuilder
        {
            { "one", Format(origin.RoutePoint) },
            { "many", string.Join(',', cities.Select(c => Format(c.RoutePoint))) },
            { "time", TransitousRouteProvider.ToUtc(start) },
            { "maxTravelTime", MaxTravelTime.TotalMinutes.ToString(CultureInfo.InvariantCulture) },
            { "maxPreTransitTime", TransitousRouteProvider.MaxWalkSeconds },
            { "maxPostTransitTime", TransitousRouteProvider.MaxWalkSeconds },
            { "arriveBy", "false" }
        };

        try
        {
            using var client = http.CreateClient(TransitousRouteProvider.HttpClientName);
            var response = await client.GetFromJsonAsync<Response>("api/experimental/one-to-many-intermodal" + query.ToQueryString(), ct);
            if (response?.TransitDurations is not { } durations || durations.Count != cities.Length)
                throw new JsonException("Unexpected number of cities in the answer.");

            return cities.Zip(durations)
                .Where(p => p.Second.Count > 0)
                .Select(p => (p.First.Slug, TimeSpan.FromSeconds(p.Second.Min(d => d.Duration))));
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new SourceException($"Transitous did not say what is reachable from {origin.Slug}.", e);
        }
    }

    private static string Format(GeoPoint p) => string.Create(CultureInfo.InvariantCulture, $"{p.Latitude};{p.Longitude}");

    /// <param name="TransitDurations">For each city, the fastest journey per number of changes; empty when out of reach.</param>
    private sealed record Response([property: System.Text.Json.Serialization.JsonPropertyName("transit_durations")]
        IReadOnlyList<IReadOnlyList<Option>>? TransitDurations);
    private sealed record Option(double Duration);
}
