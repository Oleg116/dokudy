using System.Threading.RateLimiting;

namespace Dokudy.Api.Pricing;

/// <summary>Spaces requests out. A LiteAPI sandbox key allows 5 requests per second.</summary>
public sealed class ThrottlingHandler(TokenBucketRateLimiter limiter) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using var lease = await limiter.AcquireAsync(1, ct);
        if (!lease.IsAcquired)
            throw new HttpRequestException("Too many requests queued for LiteAPI.");
        return await base.SendAsync(request, ct);
    }

    public static TokenBucketRateLimiter CreateLimiter(int requestsPerSecond) => new(new TokenBucketRateLimiterOptions
    {
        TokenLimit = 1,
        TokensPerPeriod = 1,
        ReplenishmentPeriod = TimeSpan.FromSeconds(1.0 / requestsPerSecond),
        QueueLimit = 500,
        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
    });
}
