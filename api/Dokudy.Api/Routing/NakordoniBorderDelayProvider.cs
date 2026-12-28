using System.Text.Json;
using Dokudy.Api.Catalog;
using Microsoft.Extensions.Caching.Memory;

namespace Dokudy.Api.Routing;

/// <summary>
/// Typical bus queues for the weekday and hour of crossing, from https://nakordoni.eu.
/// Trains are not covered and keep the estimate, as does any crossing without data.
/// </summary>
public sealed class NakordoniBorderDelayProvider(
    IHttpClientFactory http, IMemoryCache cache, CityCatalog catalog, TimeProvider time,
    ILogger<NakordoniBorderDelayProvider> logger) : IBorderDelayProvider
{
    public const string HttpClientName = "nakordoni";

    private const double RoadFactor = 1.2;
    private const double BusKmPerHour = 65;
    private const int HoursAround = 2;
    /// <summary>A longer way round means the bus uses a crossing we have no data for, e.g. to Moldova.</summary>
    private const double MaxDetour = 1.25;

    /// <summary>Of the five hours around the crossing; fewer known values say too little.</summary>
    private const int MinKnownHours = 3;

    /// <summary>Licence limit for keeping their data.</summary>
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim _loading = new(1, 1);

    /// <param name="Typical">Median number of buses waiting, by weekday from Monday and hour.</param>
    /// <param name="High">The same, 75th percentile.</param>
    private sealed record Statistics(
        decimal?[][] Typical, decimal?[][] High, decimal MinutesPerBus, TimeZoneInfo Zone, DateTimeOffset UpdatedAt);

    private sealed record CacheEntry(Statistics? Statistics);

    public async Task<BorderDelay> GetAsync(Leg leg, CancellationToken ct)
    {
        var estimate = EstimatedBorderDelayProvider.Estimate(catalog, leg);
        if (leg.Mode == LegMode.Train || catalog.Transport.BorderCrossings.Count == 0)
            return estimate;

        // The timetable does not name the crossing, so take the one with the smallest detour.
        var crossing = catalog.Transport.BorderCrossings.MinBy(c => KmTo(leg.From, c) + KmTo(leg.To, c))!;
        if (KmTo(leg.From, crossing) + KmTo(leg.To, crossing) > Geo.DistanceKm(
                leg.From.Latitude, leg.From.Longitude, leg.To.Latitude, leg.To.Longitude) * RoadFactor * MaxDetour)
            return estimate;

        var statistics = await GetStatisticsAsync(leg.From.InUkraine ? crossing.ExitId : crossing.EntryId, ct);
        if (statistics is null)
            return estimate;

        var kmBefore = KmTo(leg.From, crossing);
        var km = kmBefore + KmTo(leg.To, crossing);
        var duration = leg.Arrival - leg.Departure;
        var atBorder = TimeZoneInfo.ConvertTime(leg.Departure + duration * (kmBefore / Math.Max(km, 1)), statistics.Zone);

        if (Around(statistics.Typical, atBorder) is not { Count: >= MinKnownHours } typical
            || Around(statistics.High, atBorder) is not { Count: >= MinKnownHours } high)
            return estimate;

        // Bus timetables already allow for some waiting: whatever is left after the driving time.
        var allowance = Math.Max(0, duration.TotalMinutes - km / BusKmPerHour * 60);
        return new BorderDelay(
            Delay(typical.Average(), statistics.MinutesPerBus, allowance),
            // An empty road in the statistics is no promise: keep at least our usual delay as the worst case.
            Math.Max(Delay(high.Max(), statistics.MinutesPerBus, allowance), estimate.LikelyMinutes),
            new BorderStatistics(crossing.Name, statistics.UpdatedAt, statistics.UpdatedAt + MaxAge));
    }

    private static double KmTo(Stop stop, CrossingPoint crossing) =>
        Geo.DistanceKm(stop.Latitude, stop.Longitude, crossing.Latitude, crossing.Longitude) * RoadFactor;

    private static int Delay(decimal buses, decimal minutesPerBus, double allowance) =>
        (int)Math.Round(Math.Max(0, (double)(buses * minutesPerBus) - allowance));

    /// <summary>Known values within a few hours: single hours are noisy and often missing.</summary>
    private static List<decimal> Around(decimal?[][] week, DateTimeOffset at)
    {
        var values = new List<decimal>();
        for (var shift = -HoursAround; shift <= HoursAround; shift++)
        {
            var hour = at.AddHours(shift);
            if (week[((int)hour.DayOfWeek + 6) % 7][hour.Hour] is { } value)
                values.Add(value);
        }
        return values;
    }

    private async Task<Statistics?> GetStatisticsAsync(string id, CancellationToken ct)
    {
        var key = $"nakordoni:{id}";
        if (cache.TryGetValue(key, out CacheEntry? cached))
            return cached!.Statistics;

        // Many cities share a crossing, so load it once.
        await _loading.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(key, out cached))
                return cached!.Statistics;

            var statistics = await LoadAsync(id, ct);
            var remaining = statistics is null ? TimeSpan.Zero : statistics.UpdatedAt + MaxAge - time.GetUtcNow();
            if (remaining <= TimeSpan.Zero)
                statistics = null;

            cache.Set(key, new CacheEntry(statistics), statistics is null ? RetryAfter : remaining);
            return statistics;
        }
        finally
        {
            _loading.Release();
        }
    }

    private async Task<Statistics?> LoadAsync(string id, CancellationToken ct)
    {
        try
        {
            using var client = http.CreateClient(HttpClientName);
            var week = (await client.GetFromJsonAsync<Envelope<WeekData>>($"day-stats?ppid={id}", Json, ct))?.Data;
            var queue = (await client.GetFromJsonAsync<Envelope<List<QueuePoint>>>($"queue?ppid={id}", Json, ct))?.Data;
            if (week is not { Matrix.Length: 7, Hi.Length: 7 }
                || queue?.Where(q => q.AvgCars > 0 && q.WaitTime > 0).MaxBy(q => q.Time) is not { } latest)
                return null;

            return new Statistics(week.Matrix, week.Hi, latest.WaitTime / latest.AvgCars,
                TimeZoneInfo.FindSystemTimeZoneById(week.Tz), DateTimeOffset.FromUnixTimeSeconds(week.GeneratedAt));
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TimeZoneNotFoundException
                                      or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(e, "No border statistics for {Checkpoint}, using the estimate", id);
            return null;
        }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private sealed record Envelope<T>(T? Data);
    private sealed record WeekData(decimal?[][] Matrix, decimal?[][] Hi, string Tz, long GeneratedAt);
    private sealed record QueuePoint(long Time, decimal AvgCars, decimal WaitTime);
}
