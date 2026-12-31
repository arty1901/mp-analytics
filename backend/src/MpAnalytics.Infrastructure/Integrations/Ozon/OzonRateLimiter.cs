using System.Collections.Concurrent;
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
        [OzonRateLimitedMethod.Funnel] = new SemaphoreSlim(1, 1),
        [OzonRateLimitedMethod.Reviews] = new SemaphoreSlim(1, 1),
        [OzonRateLimitedMethod.Questions] = new SemaphoreSlim(1, 1),
        [OzonRateLimitedMethod.Search] = new SemaphoreSlim(1, 1),
        [OzonRateLimitedMethod.Finance] = new SemaphoreSlim(1, 1),
        [OzonRateLimitedMethod.Supplies] = new SemaphoreSlim(1, 1),
        [OzonRateLimitedMethod.Competitors] = new SemaphoreSlim(1, 1),
    };
    private readonly ConcurrentDictionary<OzonRateLimitedMethod, DateTimeOffset> nextAllowedAt = new();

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
            OzonRateLimitedMethod.Funnel => optionsValue.FunnelPerMinute,
            OzonRateLimitedMethod.Reviews => optionsValue.ReviewsPerMinute,
            OzonRateLimitedMethod.Questions => optionsValue.QuestionsPerMinute,
            OzonRateLimitedMethod.Search => optionsValue.SearchPerMinute,
            OzonRateLimitedMethod.Finance => optionsValue.FinancePerMinute,
            OzonRateLimitedMethod.Supplies => optionsValue.SuppliesPerMinute,
            OzonRateLimitedMethod.Competitors => optionsValue.CompetitorsPerMinute,
            _ => throw new InvalidOperationException($"Unknown Ozon rate-limited method '{method}'."),
        };

        var interval = TimeSpan.FromMinutes(1d / requestsPerMinute);
        // 5% headroom keeps boundary timing jitter from tripping provider 429s.
        return interval + TimeSpan.FromTicks(interval.Ticks / 20);
    }
}
