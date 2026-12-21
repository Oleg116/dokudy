using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace Dokudy.Api.Pricing;

/// <summary>Official National Bank of Ukraine exchange rate.</summary>
public sealed class NbuExchangeRates(IHttpClientFactory http, IMemoryCache cache)
{
    public const string HttpClientName = "nbu";

    private sealed record Rate(decimal Value);

    public async Task<decimal> EurToUahAsync(CancellationToken ct)
    {
        const string key = "nbu:eur";
        if (cache.TryGetValue(key, out Rate? cached))
            return cached!.Value;

        try
        {
            using var client = http.CreateClient(HttpClientName);
            var json = await client.GetFromJsonAsync<JsonElement>("NBUStatService/v1/statdirectory/exchange?valcode=EUR&json", ct);
            var rate = new Rate(json[0].GetProperty("rate").GetDecimal());
            cache.Set(key, rate, TimeSpan.FromHours(6));
            return rate.Value;
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            throw new PriceSourceException("NBU did not return the euro rate.", e);
        }
    }
}
