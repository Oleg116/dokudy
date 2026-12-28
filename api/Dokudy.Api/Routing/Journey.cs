using Dokudy.Api.Catalog;

namespace Dokudy.Api.Routing;

public enum LegMode { Walk, Local, Bus, Train }

/// <param name="InUkraine">Which side of the border the stop is on.</param>
public sealed record Stop(string Name, double Latitude, double Longitude, bool InUkraine);

/// <param name="Departure">Local time at the departure stop.</param>
/// <param name="Arrival">Local time at the arrival stop.</param>
/// <param name="FarePerPerson">Estimated ticket price, UAH.</param>
/// <param name="BorderDelay">Set when the leg crosses the Ukrainian border.</param>
public sealed record Leg(
    LegMode Mode, string? Line, string? Operator, Stop From, Stop To,
    DateTimeOffset Departure, DateTimeOffset Arrival,
    decimal FarePerPerson, BorderDelay? BorderDelay = null)
{
    public bool CrossesBorder => Mode != LegMode.Walk && From.InUkraine != To.InUkraine;
}

public sealed record Journey(IReadOnlyList<Leg> Legs)
{
    public DateTimeOffset Departure => Legs[0].Departure;
    public DateTimeOffset Arrival => Legs[^1].Arrival;
    /// <summary>Arrival with a usual border delay.</summary>
    public DateTimeOffset LikelyArrival => Arrival.AddMinutes(LikelyMinutes - ScheduledMinutes);
    public int Transfers => Math.Max(0, Legs.Count(l => l.Mode != LegMode.Walk) - 1);
    public int ScheduledMinutes => (int)(Arrival - Departure).TotalMinutes;
    public int LikelyMinutes => ScheduledMinutes + ExtraMinutes(d => d.LikelyMinutes);
    public int WorstMinutes => ScheduledMinutes + ExtraMinutes(d => d.WorstMinutes);

    /// <summary>True when a likely border delay is longer than the change that follows it.</summary>
    public bool ConnectionAtRisk => BorderLegs().Any(b => b.Slack is { } slack && slack < b.Delay.LikelyMinutes);

    /// <summary>
    /// A delay shorter than the next change is absorbed by it. A longer one means a missed connection;
    /// the next departure is unknown, so the delay itself is the least it can cost.
    /// </summary>
    private int ExtraMinutes(Func<BorderDelay, int> minutes) =>
        BorderLegs().Sum(b => b.Slack is { } slack && minutes(b.Delay) <= slack ? 0 : minutes(b.Delay));

    private IEnumerable<(BorderDelay Delay, int? Slack)> BorderLegs()
    {
        for (var i = 0; i < Legs.Count; i++)
        {
            if (Legs[i].BorderDelay is not { } delay)
                continue;

            // Missing a city bus is not a missed connection, but the ride takes time from the change.
            var between = Legs.Skip(i + 1).TakeWhile(l => l.Mode is LegMode.Walk or LegMode.Local).ToList();
            var next = Legs.ElementAtOrDefault(i + 1 + between.Count);
            yield return (delay, next is null
                ? null
                : (int)((next.Departure - Legs[i].Arrival).TotalMinutes - between.Sum(l => (l.Arrival - l.Departure).TotalMinutes)));
        }
    }
}

public interface IRouteProvider
{
    /// <summary>The most convenient route on the given day, or null when there is none.</summary>
    /// <param name="arriveSameDay">Prefer routes that arrive on that day, e.g. in time for check-in.</param>
    /// <param name="notBefore">Earliest departure, when it matters.</param>
    /// <exception cref="Pricing.SourceException">The route source failed.</exception>
    Task<Journey?> FindAsync(City from, City to, DateOnly date, bool arriveSameDay, DateTimeOffset? notBefore, CancellationToken ct);
}
