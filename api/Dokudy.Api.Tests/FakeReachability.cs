using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;
using Dokudy.Api.Routing;

namespace Dokudy.Api.Tests;

/// <summary>Every city five hours away unless told otherwise; null means out of reach.</summary>
public sealed class FakeReachability(CityCatalog catalog) : IReachabilityProvider
{
    public Func<City, double?> Hours { get; set; } = _ => 5;
    public bool Failing { get; set; }

    public Task<IReadOnlyDictionary<string, TimeSpan>> GetAsync(City origin, DateOnly date, CancellationToken ct) => Failing
        ? throw new SourceException("not responding")
        : Task.FromResult<IReadOnlyDictionary<string, TimeSpan>>(catalog.Cities
            .Where(c => Hours(c) is not null)
            .ToDictionary(c => c.Slug, c => TimeSpan.FromHours(Hours(c)!.Value)));
}
