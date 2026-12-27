using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Ai;

public sealed class VarianceAnalysisServiceTests
{
    private static readonly Guid ProductA = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid ProductB = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    private static readonly DateOnly From = new(2026, 12, 4);
    private static readonly DateOnly To = new(2026, 12, 10);
    private static readonly DateOnly PreviousFrom = new(2026, 11, 27);
    private static readonly DateOnly PreviousTo = new(2026, 12, 3);

    [Fact]
    public async Task GetAsync_ComputesTotalMarketplaceCategoryAndSkuVariance()
    {
        var repository = new FakeMetricsRepository
        {
            Facts = BuildFacts(),
        };
        var service = new VarianceAnalysisService(repository);

        var result = await service.GetAsync(
            new VarianceQuery(From, To, Marketplace: null),
            CancellationToken.None);

        Assert.Equal(PreviousFrom, repository.LastFrom);
        Assert.Equal(To, repository.LastTo);
        Assert.Null(repository.LastMarketplace);

        Assert.Equal(1700m, result.Current.GmvBought);
        Assert.Equal(1250m, result.Current.GrossProfit);
        Assert.Equal(1500m, result.Previous.GmvBought);
        Assert.Equal(1000m, result.Previous.GrossProfit);
        Assert.Equal(200m, result.Delta.GmvBoughtDelta);
        Assert.Equal(250m, result.Delta.GrossProfitDelta);
        Assert.Equal(1, result.Delta.OrdersDelta);
        Assert.Equal(-1, result.Delta.UnitsBoughtDelta);
        Assert.Equal(6.86m, result.Delta.GrossMarginDeltaPp);

        var wb = Assert.Single(result.ByMarketplace, row => row.Marketplace == Marketplace.Wb);
        Assert.Equal(500m, wb.GmvBoughtDelta);
        Assert.Equal(500m, wb.GrossProfitDelta);
        var ozon = Assert.Single(result.ByMarketplace, row => row.Marketplace == Marketplace.Ozon);
        Assert.Equal(-300m, ozon.GmvBoughtDelta);
        Assert.Equal(-250m, ozon.GrossProfitDelta);

        var categoryShirts = Assert.Single(result.ByCategory, row => row.Key == "Футболки");
        Assert.Equal(500m, categoryShirts.GmvBoughtDelta);
        Assert.Equal(500m, categoryShirts.GrossProfitDelta);
        var categoryMugs = Assert.Single(result.ByCategory, row => row.Key == "Кружки");
        Assert.Equal(-300m, categoryMugs.GmvBoughtDelta);
        Assert.Equal(-250m, categoryMugs.GrossProfitDelta);

        var skuA = Assert.Single(result.BySku, row => row.ProductId == ProductA);
        Assert.Equal("SKU-A", skuA.Key);
        Assert.Equal(500m, skuA.GmvBoughtDelta);
        Assert.Equal(500m, skuA.GrossProfitDelta);
        var skuB = Assert.Single(result.BySku, row => row.ProductId == ProductB);
        Assert.Equal("SKU-B", skuB.Key);
        Assert.Equal(-300m, skuB.GmvBoughtDelta);
        Assert.Equal(-250m, skuB.GrossProfitDelta);
        Assert.Equal(ProductB, result.BySku[^1].ProductId);
    }

    [Fact]
    public async Task GetAsync_MarketplaceFilter_ReturnsOnlySelectedMarketplace()
    {
        var repository = new FakeMetricsRepository
        {
            Facts = BuildFacts(),
        };
        var service = new VarianceAnalysisService(repository);

        var result = await service.GetAsync(
            new VarianceQuery(From, To, Marketplace.Ozon),
            CancellationToken.None);

        Assert.Equal(Marketplace.Ozon, repository.LastMarketplace);
        Assert.Equal(200m, result.Current.GmvBought);
        Assert.Equal(500m, result.Previous.GmvBought);
        Assert.Equal(-300m, result.Delta.GmvBoughtDelta);
        var marketplaceRow = Assert.Single(result.ByMarketplace);
        Assert.Equal(Marketplace.Ozon, marketplaceRow.Marketplace);
        var sku = Assert.Single(result.BySku);
        Assert.Equal(ProductB, sku.ProductId);
        var category = Assert.Single(result.ByCategory);
        Assert.Equal("Кружки", category.Key);
    }

    [Fact]
    public async Task GetAsync_EmptyFacts_ReturnsZeroDeltas()
    {
        var service = new VarianceAnalysisService(new FakeMetricsRepository());

        var result = await service.GetAsync(
            new VarianceQuery(From, To, Marketplace: null),
            CancellationToken.None);

        Assert.Equal(0m, result.Delta.GmvBoughtDelta);
        Assert.Equal(0m, result.Delta.GrossProfitDelta);
        Assert.Null(result.Delta.GrossMarginDeltaPp);
        Assert.Empty(result.BySku);
        Assert.Empty(result.ByCategory);
        Assert.Equal(2, result.ByMarketplace.Count);
    }

    private static MetricsFacts BuildFacts()
    {
        var products = new ProductFact[]
        {
            new(ProductA, Marketplace.Wb, "wb-a", "SKU-A", "Футболка", "Футболки"),
            new(ProductB, Marketplace.Ozon, "ozon-b", "SKU-B", "Кружка", "Кружки"),
        };
        var sales = new SaleLineFact[]
        {
            new(
                new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
                1000m,
                1,
                false,
                Marketplace.Wb,
                ProductA,
                "SKU-A"),
            new(
                new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero),
                1500m,
                1,
                false,
                Marketplace.Wb,
                ProductA,
                "SKU-A"),
            new(
                new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero),
                500m,
                2,
                false,
                Marketplace.Ozon,
                ProductB,
                "SKU-B"),
            new(
                new DateTimeOffset(2026, 12, 6, 13, 0, 0, TimeSpan.Zero),
                200m,
                1,
                false,
                Marketplace.Ozon,
                ProductB,
                "SKU-B"),
        };
        var orders = new OrderLineFact[]
        {
            new(
                new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
                100m,
                1,
                false,
                "ord-1",
                Marketplace.Wb,
                ProductA,
                "SKU-A"),
            new(
                new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero),
                600m,
                1,
                false,
                "ord-2",
                Marketplace.Wb,
                ProductA,
                "SKU-A"),
            new(
                new DateTimeOffset(2026, 12, 6, 13, 0, 0, TimeSpan.Zero),
                200m,
                1,
                false,
                "ord-3",
                Marketplace.Ozon,
                ProductB,
                "SKU-B"),
        };
        var costs = new CostFact[]
        {
            new("SKU-A", new DateOnly(2026, 11, 1), 400m, 0m, 0m),
            new("SKU-B", new DateOnly(2026, 11, 1), 50m, 0m, 0m),
        };
        return new MetricsFacts(orders, sales, products, costs);
    }

    private sealed class FakeMetricsRepository : IMetricsRepository
    {
        public MetricsFacts Facts { get; set; } = new([], [], [], []);

        public DateOnly? LastFrom { get; private set; }

        public DateOnly? LastTo { get; private set; }

        public Marketplace? LastMarketplace { get; private set; }

        public Task<MetricsFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
        {
            LastFrom = fromDate;
            LastTo = toDate;
            LastMarketplace = marketplace;
            return Task.FromResult(Facts);
        }
    }
}
