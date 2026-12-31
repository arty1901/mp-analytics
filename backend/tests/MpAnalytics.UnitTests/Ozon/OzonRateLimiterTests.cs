using Microsoft.Extensions.Options;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Infrastructure.Integrations.Ozon;

namespace MpAnalytics.UnitTests.Ozon;

public sealed class OzonRateLimiterTests
{
    [Fact]
    public async Task WaitAsync_SameMethod_PacesConsecutiveRequests()
    {
        var timeProvider = new RecordingTimeProvider(new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        var limiter = new OzonRateLimiter(
            Options.Create(new OzonOptions { ProductsPerMinute = 1200 }),
            timeProvider);

        await limiter.WaitAsync(OzonRateLimitedMethod.Products, CancellationToken.None);
        await limiter.WaitAsync(OzonRateLimitedMethod.Products, CancellationToken.None);

        Assert.Equal([TimeSpan.FromMilliseconds(52)], timeProvider.Delays);
    }

    [Theory]
    [InlineData(OzonRateLimitedMethod.Funnel, 63000)]
    [InlineData(OzonRateLimitedMethod.Supplies, 2100)]
    public async Task DefaultOptions_MatchDocumentedProviderLimitsWithMargin(
        OzonRateLimitedMethod method,
        int expectedDelayMilliseconds)
    {
        var timeProvider = new RecordingTimeProvider(new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        var limiter = new OzonRateLimiter(Options.Create(new OzonOptions()), timeProvider);

        await limiter.WaitAsync(method, CancellationToken.None);
        await limiter.WaitAsync(method, CancellationToken.None);

        Assert.Equal(
            [TimeSpan.FromMilliseconds(expectedDelayMilliseconds)],
            timeProvider.Delays);
    }

    [Fact]
    public async Task WaitAsync_DifferentMethods_AreIndependent()
    {
        var timeProvider = new RecordingTimeProvider(new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        var limiter = new OzonRateLimiter(
            Options.Create(new OzonOptions
            {
                ProductsPerMinute = 1,
                PricesPerMinute = 1,
            }),
            timeProvider);

        await limiter.WaitAsync(OzonRateLimitedMethod.Products, CancellationToken.None);
        await limiter.WaitAsync(OzonRateLimitedMethod.Prices, CancellationToken.None);

        Assert.Empty(timeProvider.Delays);
    }

    [Fact]
    public async Task WaitAsync_ConcurrentDifferentMethods_IsThreadSafe()
    {
        var methods = Enum.GetValues<OzonRateLimitedMethod>();
        for (var round = 0; round < 300; round++)
        {
            var limiter = new OzonRateLimiter(
                Options.Create(new OzonOptions
                {
                    ProductsPerMinute = 60,
                    ProductInfoPerMinute = 60,
                    PricesPerMinute = 60,
                    StocksPerMinute = 60,
                    PostingsPerMinute = 60,
                    AdsPerMinute = 60,
                    FunnelPerMinute = 60,
                    ReviewsPerMinute = 60,
                    QuestionsPerMinute = 60,
                    SearchPerMinute = 60,
                    FinancePerMinute = 60,
                    SuppliesPerMinute = 60,
                    CompetitorsPerMinute = 60,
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
    public async Task WaitAsync_CancelledToken_Throws()
    {
        var limiter = new OzonRateLimiter(Options.Create(new OzonOptions()), TimeProvider.System);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => limiter.WaitAsync(OzonRateLimitedMethod.Stocks, cancellation.Token));
    }
}
