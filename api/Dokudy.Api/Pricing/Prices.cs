using Dokudy.Api.Catalog;

namespace Dokudy.Api.Pricing;

public enum PriceType
{
    /// <summary>Our own estimate.</summary>
    Estimate,
    /// <summary>From the supplier's test environment; may differ from the real price.</summary>
    Sandbox,
    /// <summary>Current price from the supplier.</summary>
    Live
}

/// <param name="Amount">Total in UAH for all guests and nights.</param>
public sealed record StayQuote(decimal Amount, string? Hotel, PriceType Type, DateOnly UpdatedAt);

/// <param name="Amount">Round-trip total in UAH for all travellers.</param>
public sealed record TransportQuote(decimal Amount, PriceType Type, DateOnly UpdatedAt);

public interface IStayPriceProvider
{
    /// <summary>Cheapest stay for these dates, or null when nothing is available.</summary>
    /// <exception cref="PriceSourceException">The price source failed.</exception>
    Task<StayQuote?> GetCheapestAsync(City city, int people, DateOnly checkIn, int nights, CancellationToken ct);
}

public interface ITransportPriceProvider
{
    TransportQuote GetRoundTrip(City origin, City destination, int people);
}

public sealed class PriceSourceException(string message, Exception? inner = null) : Exception(message, inner);

public static class Rooms
{
    /// <summary>Two people per room; the last room may have one.</summary>
    public static int For(int people) => (people + 1) / 2;
}
