using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Wb;

namespace MpAnalytics.Infrastructure.Integrations.Wb;

public sealed class WbRateLimiter(IOptions<WbOptions> options, TimeProvider timeProvider) : IWbRateLimiter
{
    private readonly Dictionary<WbRateLimitedMethod, SemaphoreSlim> gates = new()
    {
        [WbRateLimitedMethod.Cards] = new SemaphoreSlim(1, 1),
        [WbRateLimitedMethod.Prices] = new SemaphoreSlim(1, 1),
        [WbRateLimitedMethod.Stocks] = new SemaphoreSlim(1, 1),
        [WbRateLimitedMethod.Orders] = new SemaphoreSlim(1, 1),
        [WbRateLimitedMethod.Sales] = new SemaphoreSlim(1, 1),
        [WbRateLimitedMethod.Ads] = new SemaphoreSlim(1, 1),
        [WbRateLimitedMethod.Funnel] = new SemaphoreSlim(1, 1),
        [WbRateLimitedMethod.Reviews] = new SemaphoreSlim(1, 1),
        [WbRateLimitedMethod.Questions] = new SemaphoreSlim(1, 1),
        [WbRateLimitedMethod.Search] = new SemaphoreSlim(1, 1),
        [WbRateLimitedMethod.Finance] = new SemaphoreSlim(1, 1),
        [WbRateLimitedMethod.Supplies] = new SemaphoreSlim(1, 1),
    };
    private readonly ConcurrentDictionary<WbRateLimitedMethod, DateTimeOffset> nextAllowedAt = new();

    public async Task WaitAsync(WbRateLimitedMethod method, CancellationToken cancellationToken)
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

    private TimeSpan IntervalFor(WbRateLimitedMethod method)
    {
        var optionsValue = options.Value;
        var requestsPerMinute = method switch
        {
            WbRateLimitedMethod.Cards => optionsValue.CardsPerMinute,
            WbRateLimitedMethod.Prices => optionsValue.PricesPerMinute,
            WbRateLimitedMethod.Stocks => optionsValue.StocksPerMinute,
            WbRateLimitedMethod.Orders => optionsValue.OrdersPerMinute,
            WbRateLimitedMethod.Sales => optionsValue.SalesPerMinute,
            WbRateLimitedMethod.Ads => optionsValue.AdsPerMinute,
            WbRateLimitedMethod.Funnel => optionsValue.FunnelPerMinute,
            WbRateLimitedMethod.Reviews => optionsValue.ReviewsPerMinute,
            WbRateLimitedMethod.Questions => optionsValue.QuestionsPerMinute,
            WbRateLimitedMethod.Search => optionsValue.SearchPerMinute,
            WbRateLimitedMethod.Finance => optionsValue.FinancePerMinute,
            WbRateLimitedMethod.Supplies => optionsValue.SuppliesPerMinute,
            _ => throw new InvalidOperationException($"Unknown WB rate-limited method '{method}'."),
        };

        var interval = TimeSpan.FromMinutes(1d / requestsPerMinute);
        // 5% headroom keeps boundary timing jitter from tripping provider 429s.
        return interval + TimeSpan.FromTicks(interval.Ticks / 20);
    }
}
