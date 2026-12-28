using Dokudy.Api.Catalog;
using Dokudy.Api.Routing;

namespace Dokudy.Api.Tests;

/// <summary>A direct train, five hours by default, for 500 each way, with no network access.</summary>
public sealed class FakeRoutes : IRouteProvider
{
    public static readonly TransportEstimates Estimates = new(
        new(new(20, 0), new(70, 0), new(100, 1), new(100, 2), new(300, 3)),
        new(Bus: new(180, 600), Train: new(60, 180)),
        [new("Краківець", 49.967, 23.116, "exit", "entry"), new("Чоп", 48.416, 22.170, "far", "far")]);

    public Func<City, bool> Missing { get; set; } = _ => false;
    public double Hours { get; set; } = 5;
    public TimeOnly DepartsAt { get; set; } = new(9, 0);
    public DateOnly? NoWayBackOn { get; set; }

    public Task<Journey?> FindAsync(City from, City to, DateOnly date, bool arriveSameDay, DateTimeOffset? notBefore, CancellationToken ct)
    {
        var departure = new DateTimeOffset(date.ToDateTime(DepartsAt), TimeSpan.FromHours(2));
        return Task.FromResult(Missing(to) || date == NoWayBackOn || departure < notBefore ? null : new Journey([new Leg(LegMode.Train, "1", null,
            new(from.Name, 0, 0, true), new(to.Name, 0, 0, true), departure, departure.AddHours(Hours), 500)]));
    }
}
