using Microsoft.Extensions.Options;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Integrations.Wb;

namespace MpAnalytics.UnitTests.Wb;

public sealed class WbRateLimiterTests
{
    [Fact]
    public async Task WaitAsync_SameMethod_PacesConsecutiveRequests()
    {
        var timeProvider = new RecordingTimeProvider(new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        var limiter = new WbRateLimiter(
            Options.Create(new WbOptions { CardsPerMinute = 1200 }),
            timeProvider);

        await limiter.WaitAsync(WbRateLimitedMethod.Cards, CancellationToken.None);
        await limiter.WaitAsync(WbRateLimitedMethod.Cards, CancellationToken.None);

        Assert.Equal([TimeSpan.FromMilliseconds(52)], timeProvider.Delays);
    }

    [Fact]
    public async Task WaitAsync_Ads_PacesWithSafetyMarginBelowProviderLimit()
    {
        var timeProvider = new RecordingTimeProvider(new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        var limiter = new WbRateLimiter(
            Options.Create(new WbOptions { AdsPerMinute = 3 }),
            timeProvider);

        await limiter.WaitAsync(WbRateLimitedMethod.Ads, CancellationToken.None);
        await limiter.WaitAsync(WbRateLimitedMethod.Ads, CancellationToken.None);

        Assert.Equal([TimeSpan.FromSeconds(21)], timeProvider.Delays);
    }

    [Theory]
    [InlineData(WbRateLimitedMethod.Funnel, 21000)]
    [InlineData(WbRateLimitedMethod.Search, 21000)]
    [InlineData(WbRateLimitedMethod.Finance, 63000)]
    [InlineData(WbRateLimitedMethod.Supplies, 2100)]
    public async Task DefaultOptions_MatchDocumentedProviderLimitsWithMargin(
        WbRateLimitedMethod method,
        int expectedDelayMilliseconds)
    {
        var timeProvider = new RecordingTimeProvider(new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        var limiter = new WbRateLimiter(Options.Create(new WbOptions()), timeProvider);

        await limiter.WaitAsync(method, CancellationToken.None);
        await limiter.WaitAsync(method, CancellationToken.None);

        Assert.Equal(
            [TimeSpan.FromMilliseconds(expectedDelayMilliseconds)],
            timeProvider.Delays);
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
        var timeProvider = new RecordingTimeProvider(new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        var limiter = new WbRateLimiter(
            Options.Create(new WbOptions
            {
                CardsPerMinute = 1,
                OrdersPerMinute = 1,
            }),
            timeProvider);

        await limiter.WaitAsync(WbRateLimitedMethod.Cards, CancellationToken.None);
        await limiter.WaitAsync(WbRateLimitedMethod.Orders, CancellationToken.None);

        Assert.Empty(timeProvider.Delays);
    }
}
