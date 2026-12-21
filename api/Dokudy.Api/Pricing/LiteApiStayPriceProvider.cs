using System.Text.Json;
using Dokudy.Api.Catalog;
using Microsoft.Extensions.Caching.Memory;

namespace Dokudy.Api.Pricing;

/// <summary>Accommodation prices from LiteAPI (Nuitée Connect).</summary>
public sealed class LiteApiStayPriceProvider(
    IHttpClientFactory http, NbuExchangeRates exchange, IMemoryCache cache, TimeProvider time) : IStayPriceProvider
{
    public const string HttpClientName = "liteapi";

    private const int NoAvailability = 2001;
    private const int TooManyRequests = 4290;
    private const int MaxAttempts = 3;
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(30);

    /// <summary>Wrapper that lets "no availability" be cached too.</summary>
    private sealed record CacheEntry(StayQuote? Quote);

    public async Task<StayQuote?> GetCheapestAsync(City city, int people, DateOnly checkIn, int nights, CancellationToken ct)
    {
        var key = $"liteapi:{city.Slug}:{people}:{checkIn:yyyy-MM-dd}:{nights}";
        if (cache.TryGetValue(key, out CacheEntry? cached))
            return cached!.Quote;

        var quote = await FetchAsync(city, people, checkIn, nights, ct);
        cache.Set(key, new CacheEntry(quote), CacheFor);
        return quote;
    }

    private async Task<StayQuote?> FetchAsync(City city, int people, DateOnly checkIn, int nights, CancellationToken ct)
    {
        var request = new
        {
            latitude = city.Latitude,
            longitude = city.Longitude,
            radius = city.Destination!.SearchRadius,
            checkin = checkIn.ToString("yyyy-MM-dd"),
            checkout = checkIn.AddDays(nights).ToString("yyyy-MM-dd"),
            // Not UAH: LiteAPI returns far fewer Ukrainian hotels when asked for hryvnia prices.
            currency = "EUR",
            guestNationality = "UA",
            occupancies = Enumerable.Range(0, Rooms.For(people)).Select(i => new { adults = Math.Min(2, people - i * 2) }),
            maxRatesPerHotel = 1,
            limit = 1000,
            timeout = 10
        };

        var body = await SendAsync(request, city, ct);
        if (body is null)
            return null;

        var cheapest = (body.Data ?? [])
            .SelectMany(h => (h.RoomTypes ?? []).Where(r => r.OfferRetailRate is { Amount: > 0, Currency: "EUR" })
                .Select(r => (h.HotelId, Price: r.OfferRetailRate!.Amount + ExtraTaxes(r))))
            .OrderBy(o => o.Price)
            .FirstOrDefault();
        if (cheapest.HotelId is null)
            return null;

        return new StayQuote(
            cheapest.Price * await exchange.EurToUahAsync(ct),
            body.Hotels?.FirstOrDefault(h => h.Id == cheapest.HotelId)?.Name,
            body.Sandbox ? PriceType.Sandbox : PriceType.Live,
            KyivTime.Today(time));
    }

    /// <summary>Returns null when nothing is available.</summary>
    private async Task<LiteApiRates?> SendAsync(object request, City city, CancellationToken ct)
    {
        try
        {
            using var client = http.CreateClient(HttpClientName);
            for (var attempt = 1; ; attempt++)
            {
                using var response = await client.PostAsJsonAsync("v3.0/hotels/rates", request, ct);
                var text = await response.Content.ReadAsStringAsync(ct);
                // LiteAPI reports errors in the body, so check it before the status code.
                var body = text.TrimStart().StartsWith('{')
                    ? JsonSerializer.Deserialize<LiteApiRates>(text, JsonSerializerOptions.Web)
                    : null;

                if (body?.Error is not { } error)
                {
                    response.EnsureSuccessStatusCode();
                    return body;
                }
                if (error.Code == NoAvailability)
                    return null;
                if (error.Code != TooManyRequests || attempt == MaxAttempts)
                    throw new PriceSourceException($"LiteAPI: {error.Code} {error.Message}");

                await Task.Delay(TimeSpan.FromSeconds(attempt), time, ct);
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new PriceSourceException($"LiteAPI returned no prices for {city.Slug}.", e);
        }
    }

    /// <summary>Taxes not included in the price; the guest pays them either way.</summary>
    private static decimal ExtraTaxes(LiteApiRoomType room) =>
        (room.Rates ?? []).SelectMany(r => r.RetailRate?.TaxesAndFees ?? [])
            .Where(t => !t.Included && t.Currency == "EUR").Sum(t => t.Amount);

    private sealed record LiteApiRates(
        IReadOnlyList<LiteApiHotelRates>? Data, IReadOnlyList<LiteApiHotel>? Hotels, bool Sandbox, LiteApiError? Error);
    private sealed record LiteApiError(int Code, string? Message);
    private sealed record LiteApiHotel(string Id, string? Name);
    private sealed record LiteApiHotelRates(string HotelId, IReadOnlyList<LiteApiRoomType>? RoomTypes);
    private sealed record LiteApiRoomType(LiteApiMoney? OfferRetailRate, IReadOnlyList<LiteApiRate>? Rates);
    private sealed record LiteApiRate(LiteApiRetailRate? RetailRate);
    private sealed record LiteApiRetailRate(IReadOnlyList<LiteApiTax>? TaxesAndFees);
    private sealed record LiteApiMoney(decimal Amount, string? Currency);
    private sealed record LiteApiTax(bool Included, decimal Amount, string? Currency);
}
