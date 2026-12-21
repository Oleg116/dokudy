using System.Collections.Concurrent;
using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;

namespace Dokudy.Api.Tests;

/// <summary>Stays at a fixed price per room per night, with no network access.</summary>
public sealed class FakeStays : IStayPriceProvider
{
    public static readonly DateOnly Updated = new(2026, 12, 21);

    public Func<City, int, decimal?> PerNight { get; set; } = (_, _) => 500;
    public Func<City, bool> Failing { get; set; } = _ => false;
    public ConcurrentBag<(string City, DateOnly CheckIn, int Nights)> Calls { get; } = [];

    public Task<StayQuote?> GetCheapestAsync(City city, int people, DateOnly checkIn, int nights, CancellationToken ct)
    {
        Calls.Add((city.Slug, checkIn, nights));
        if (Failing(city))
            throw new PriceSourceException("not responding");
        return Task.FromResult(PerNight(city, nights) is { } price
            ? new StayQuote(price * Rooms.For(people) * nights, "Hotel", PriceType.Sandbox, Updated)
            : null);
    }
}
