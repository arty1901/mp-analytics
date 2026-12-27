using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;

namespace MpAnalytics.UnitTests.Analytics;

public sealed class FunnelMetricsServiceTests
{
    private static readonly DateOnly From = new(2026, 12, 10);
    private static readonly DateOnly To = new(2026, 12, 11);
    private static readonly Guid ProductA = Guid.CreateVersion7();
    private static readonly Guid ProductB = Guid.CreateVersion7();

    [Fact]
    public async Task GetAsync_CalculatesTotalsConversionsSeriesAndPreviousPeriod()
    {
        var facts = new FunnelFacts(
        [
            new(From, Marketplace.Wb, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 100, 20, 10, 8),
            new(To, Marketplace.Wb, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 50, 10, 5, 4),
            new(From, Marketplace.Ozon, ProductB, "oz-2", "OZ-B", "Кружка", "Посуда", 200, 40, 20, 10),
            new(new DateOnly(2026, 12, 9), Marketplace.Wb, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 120, 30, 10, 5),
        ]);
        var service = new FunnelMetricsService(new FakeFunnelRepository(facts));

        var result = await service.GetAsync(
            new FunnelQuery(From, To, Marketplace: null, Category: null, Sku: null),
            CancellationToken.None);

        Assert.Equal(350, result.Current.Views);
        Assert.Equal(70, result.Current.AddToCart);
        Assert.Equal(35, result.Current.Orders);
        Assert.Equal(22, result.Current.Buyouts);
        Assert.Equal(20m, result.Current.ViewToCartPercent);
        Assert.Equal(50m, result.Current.CartToOrderPercent);
        Assert.Equal(62.86m, result.Current.OrderToBuyoutPercent);
        Assert.Equal(6.29m, result.Current.OverallConversionPercent);
        Assert.Equal(120, result.Previous.Views);
        Assert.Equal(2, result.Series.Count);
        Assert.Equal(300, result.Series[0].Views);
        Assert.Equal(50, result.Series[1].Views);
        Assert.Equal(2, result.BySku.Count);
        Assert.Equal(ProductB, result.BySku[0].ProductId);
        Assert.Equal(["Одежда", "Посуда"], result.Categories);
    }

    [Fact]
    public async Task GetAsync_AppliesMarketplaceCategoryAndSkuFilters()
    {
        var facts = new FunnelFacts(
        [
            new(From, Marketplace.Wb, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 100, 20, 10, 8),
            new(From, Marketplace.Ozon, ProductB, "oz-2", "OZ-B", "Кружка", "Посуда", 200, 40, 20, 10),
        ]);
        var service = new FunnelMetricsService(new FakeFunnelRepository(facts));

        var byMarketplace = await service.GetAsync(
            new FunnelQuery(From, To, Marketplace.Ozon, Category: null, Sku: null),
            CancellationToken.None);
        var byCategory = await service.GetAsync(
            new FunnelQuery(From, To, Marketplace: null, Category: "одежда", Sku: null),
            CancellationToken.None);
        var bySku = await service.GetAsync(
            new FunnelQuery(From, To, Marketplace: null, Category: null, Sku: "oz-2"),
            CancellationToken.None);

        Assert.Equal(200, byMarketplace.Current.Views);
        Assert.Equal(100, byCategory.Current.Views);
        Assert.Equal(200, bySku.Current.Views);
        Assert.Single(bySku.BySku);
        Assert.Equal(ProductB, bySku.BySku[0].ProductId);
    }

    [Fact]
    public async Task GetAsync_EmptyData_ReturnsNullConversionsAndZeroPoints()
    {
        var service = new FunnelMetricsService(new FakeFunnelRepository(new FunnelFacts([])));

        var result = await service.GetAsync(
            new FunnelQuery(From, To, Marketplace: null, Category: null, Sku: null),
            CancellationToken.None);

        Assert.Equal(0, result.Current.Views);
        Assert.Null(result.Current.ViewToCartPercent);
        Assert.Null(result.Current.OverallConversionPercent);
        Assert.Empty(result.BySku);
        Assert.Empty(result.Categories);
        Assert.Equal(2, result.Series.Count);
        Assert.All(result.Series, point => Assert.Equal(0, point.Views));
    }

    [Fact]
    public async Task GetAsync_InvalidPeriod_Throws()
    {
        var service = new FunnelMetricsService(new FakeFunnelRepository(new FunnelFacts([])));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetAsync(
            new FunnelQuery(To, From, null, null, null),
            CancellationToken.None));
    }

    private sealed class FakeFunnelRepository(FunnelFacts facts) : IFunnelRepository
    {
        public Task<FunnelFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }
}
