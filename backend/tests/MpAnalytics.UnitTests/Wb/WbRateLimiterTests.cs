using System.Diagnostics;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Integrations.Wb;

namespace MpAnalytics.UnitTests.Wb;

public sealed class WbRateLimiterTests
{
    [Fact]
    public async Task WaitAsync_SameMethod_PacesConsecutiveRequests()
    {
        var limiter = new WbRateLimiter(
            Options.Create(new WbOptions { CardsPerMinute = 1200 }),
            TimeProvider.System);

        await limiter.WaitAsync(WbRateLimitedMethod.Cards, CancellationToken.None);
        var stopwatch = Stopwatch.StartNew();
        await limiter.WaitAsync(WbRateLimitedMethod.Cards, CancellationToken.None);
        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed >= TimeSpan.FromMilliseconds(30),
            $"Elapsed: {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task WaitAsync_ConcurrentDifferentMethods_IsThreadSafe()
    {
        var methods = Enum.GetValues<WbRateLimitedMethod>();
        for (var round = 0; round < 300; round++)
        {
            var limiter = new WbRateLimiter(
                Options.Create(new WbOptions
                {
                    CardsPerMinute = 60,
                    PricesPerMinute = 60,
                    StocksPerMinute = 60,
                    OrdersPerMinute = 60,
                    SalesPerMinute = 60,
                    AdsPerMinute = 60,
                    FunnelPerMinute = 60,
                    ReviewsPerMinute = 60,
                    QuestionsPerMinute = 60,
                    SearchPerMinute = 60,
                    FinancePerMinute = 60,
                    SuppliesPerMinute = 60,
                }),
                TimeProvider.System);
            using var barrier = new Barrier(methods.Length);
            var tasks = methods
                .Select(method => Task.Factory.StartNew(
                    async () =>
                    {
                        barrier.SignalAndWait();
                        await limiter.WaitAsync(method, CancellationToken.None);
                    },
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default).Unwrap())
                .ToArray();

            await Task.WhenAll(tasks);
        }
    }

    [Fact]
    public async Task WaitAsync_DifferentMethods_AreIndependent()
    {
        var limiter = new WbRateLimiter(
            Options.Create(new WbOptions
            {
                CardsPerMinute = 1,
                OrdersPerMinute = 1,
            }),
            TimeProvider.System);

        await limiter.WaitAsync(WbRateLimitedMethod.Cards, CancellationToken.None);
        var stopwatch = Stopwatch.StartNew();
        await limiter.WaitAsync(WbRateLimitedMethod.Orders, CancellationToken.None);
        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(1),
            $"Elapsed: {stopwatch.Elapsed}");
    }
}
