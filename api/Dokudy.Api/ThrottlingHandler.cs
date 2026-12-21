using System.Threading.RateLimiting;

namespace Dokudy.Api;

/// <summary>Spaces out requests to an external API.</summary>
public sealed class ThrottlingHandler(RateLimiter limiter) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using var lease = await limiter.AcquireAsync(1, ct);
        if (!lease.IsAcquired)
            throw new HttpRequestException($"Too many requests queued for {request.RequestUri?.Host}.");
        return await base.SendAsync(request, ct);
    }

    public static RateLimiter CreateLimiter(int requestsPerSecond) => new TokenBucketRateLimiter(new()
    {
        TokenLimit = 1,
        TokensPerPeriod = 1,
        ReplenishmentPeriod = TimeSpan.FromSeconds(1.0 / requestsPerSecond),
        QueueLimit = 500,
        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
    });
}
