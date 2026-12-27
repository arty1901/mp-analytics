using System.Diagnostics;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Infrastructure.Integrations.Ozon;

namespace MpAnalytics.UnitTests.Ozon;

public sealed class OzonRateLimiterTests
{
    [Fact]
    public async Task WaitAsync_SameMethod_PacesConsecutiveRequests()
    {
        var limiter = new OzonRateLimiter(
            Options.Create(new OzonOptions { ProductsPerMinute = 1200 }),
            TimeProvider.System);

        await limiter.WaitAsync(OzonRateLimitedMethod.Products, CancellationToken.None);
        var stopwatch = Stopwatch.StartNew();
        await limiter.WaitAsync(OzonRateLimitedMethod.Products, CancellationToken.None);
        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed >= TimeSpan.FromMilliseconds(30),
            $"Elapsed: {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task WaitAsync_DifferentMethods_AreIndependent()
    {
        var limiter = new OzonRateLimiter(
            Options.Create(new OzonOptions
            {
                ProductsPerMinute = 1,
                PricesPerMinute = 1,
            }),
            TimeProvider.System);

        await limiter.WaitAsync(OzonRateLimitedMethod.Products, CancellationToken.None);
        var stopwatch = Stopwatch.StartNew();
        await limiter.WaitAsync(OzonRateLimitedMethod.Prices, CancellationToken.None);
        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(1),
            $"Elapsed: {stopwatch.Elapsed}");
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
