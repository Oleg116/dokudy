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

            var walk = Legs.Skip(i + 1).TakeWhile(l => l.Mode == LegMode.Walk).Sum(l => (l.Arrival - l.Departure).TotalMinutes);
            var next = Legs.Skip(i + 1).FirstOrDefault(l => l.Mode != LegMode.Walk);
            // Missing a city bus is not a missed connection.
            yield return (delay, next is null or { Mode: LegMode.Local }
                ? null
                : (int)((next.Departure - Legs[i].Arrival).TotalMinutes - walk));
        }
    }
}

public interface IRouteProvider
{
    /// <summary>The most convenient route on the given day, or null when there is none.</summary>
    /// <param name="arriveSameDay">Prefer routes that arrive on that day, e.g. in time for check-in.</param>
    /// <exception cref="Pricing.SourceException">The route source failed.</exception>
    Task<Journey?> FindAsync(City from, City to, DateOnly date, bool arriveSameDay, CancellationToken ct);
}
