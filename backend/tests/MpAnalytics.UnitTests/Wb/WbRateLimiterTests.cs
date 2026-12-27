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
