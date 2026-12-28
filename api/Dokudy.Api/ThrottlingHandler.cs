using System.Threading.RateLimiting;

namespace Dokudy.Api;

/// <summary>Queues requests to an external API. The timeout starts when a request leaves the queue.</summary>
public sealed class ThrottlingHandler(RateLimiter limiter) : DelegatingHandler
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using var lease = await limiter.AcquireAsync(1, ct);
        if (!lease.IsAcquired)
            throw new HttpRequestException($"Too many requests queued for {request.RequestUri?.Host}.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        var response = await base.SendAsync(request, timeout.Token);
        // Read the answer before letting the next request go.
        await response.Content.LoadIntoBufferAsync(timeout.Token);
        return response;
    }

    /// <summary>One request at a time.</summary>
    public static RateLimiter CreateQueue() => new ConcurrencyLimiter(new()
    {
        PermitLimit = 1,
        QueueLimit = 500,
        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
    });

    public static RateLimiter CreateLimiter(int requestsPerSecond) => new TokenBucketRateLimiter(new()
    {
        TokenLimit = 1,
        TokensPerPeriod = 1,
        ReplenishmentPeriod = TimeSpan.FromSeconds(1.0 / requestsPerSecond),
        QueueLimit = 500,
        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
    });
}
