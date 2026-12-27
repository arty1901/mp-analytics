using MpAnalytics.Core.Sync;

namespace MpAnalytics.UnitTests.Sync;

public sealed class SyncCountsTests
{
    [Fact]
    public void Zero_AllCountersAreZero()
    {
        var counts = SyncCounts.Zero;

        Assert.Equal(0, counts.Products);
        Assert.Equal(0, counts.Prices);
        Assert.Equal(0, counts.Stocks);
        Assert.Equal(0, counts.Orders);
        Assert.Equal(0, counts.Sales);
    }

    [Fact]
    public void With_UpdatesSingleCounter()
    {
        var counts = SyncCounts.Zero with { Products = 12 };

        Assert.Equal(12, counts.Products);
        Assert.Equal(0, counts.Prices);
    }
}
