using Dokudy.Api.Catalog;

namespace Dokudy.Api.Routing;

public interface IBorderDelayProvider
{
    /// <summary>Time a border-crossing leg is expected to lose on top of the timetable. Never fails.</summary>
    Task<BorderDelay> GetAsync(Leg leg, CancellationToken ct);
}

/// <summary>Fixed estimates from the catalog.</summary>
public sealed class EstimatedBorderDelayProvider(CityCatalog catalog) : IBorderDelayProvider
{
    public Task<BorderDelay> GetAsync(Leg leg, CancellationToken ct) => Task.FromResult(Estimate(catalog, leg));

    public static BorderDelay Estimate(CityCatalog catalog, Leg leg) =>
        leg.Mode == LegMode.Train ? catalog.Transport.BorderDelays.Train : catalog.Transport.BorderDelays.Bus;
}
