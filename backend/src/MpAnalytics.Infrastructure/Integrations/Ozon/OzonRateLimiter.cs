using Microsoft.Extensions.Options;
using MpAnalytics.Core.Ozon;

namespace MpAnalytics.Infrastructure.Integrations.Ozon;

public sealed class OzonRateLimiter(IOptions<OzonOptions> options, TimeProvider timeProvider) : IOzonRateLimiter
{
    private readonly Dictionary<OzonRateLimitedMethod, SemaphoreSlim> gates = new()
    {
        [OzonRateLimitedMethod.Products] = new SemaphoreSlim(1, 1),
        [OzonRateLimitedMethod.ProductInfo] = new SemaphoreSlim(1, 1),
        [OzonRateLimitedMethod.Prices] = new SemaphoreSlim(1, 1),
        [OzonRateLimitedMethod.Stocks] = new SemaphoreSlim(1, 1),
        [OzonRateLimitedMethod.Postings] = new SemaphoreSlim(1, 1),
        [OzonRateLimitedMethod.Ads] = new SemaphoreSlim(1, 1),
    };
    private readonly Dictionary<OzonRateLimitedMethod, DateTimeOffset> nextAllowedAt = [];

    public async Task WaitAsync(OzonRateLimitedMethod method, CancellationToken cancellationToken)
    {
        var gate = gates[method];
        await gate.WaitAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            if (nextAllowedAt.TryGetValue(method, out var nextAllowed) && nextAllowed > now)
            {
                await Task.Delay(nextAllowed - now, timeProvider, cancellationToken);
                now = timeProvider.GetUtcNow();
            }

            nextAllowedAt[method] = now + IntervalFor(method);
        }
        finally
        {
            gate.Release();
        }
    }

    private TimeSpan IntervalFor(OzonRateLimitedMethod method)
    {
        var optionsValue = options.Value;
        var requestsPerMinute = method switch
        {
            OzonRateLimitedMethod.Products => optionsValue.ProductsPerMinute,
            OzonRateLimitedMethod.ProductInfo => optionsValue.ProductInfoPerMinute,
            OzonRateLimitedMethod.Prices => optionsValue.PricesPerMinute,
            OzonRateLimitedMethod.Stocks => optionsValue.StocksPerMinute,
            OzonRateLimitedMethod.Postings => optionsValue.PostingsPerMinute,
            OzonRateLimitedMethod.Ads => optionsValue.AdsPerMinute,
            _ => throw new InvalidOperationException($"Unknown Ozon rate-limited method '{method}'."),
        };

        return TimeSpan.FromMinutes(1d / requestsPerMinute);
    }
}
