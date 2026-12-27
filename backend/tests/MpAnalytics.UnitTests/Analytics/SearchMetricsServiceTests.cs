using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Analytics;

public sealed class SearchMetricsServiceTests
{
    private static readonly DateOnly From = new(2026, 12, 10);
    private static readonly DateOnly To = new(2026, 12, 11);
    private static readonly DateOnly PreviousDay = new(2026, 12, 9);
    private static readonly Guid ProductA = Guid.CreateVersion7();
    private static readonly Guid ProductB = Guid.CreateVersion7();

    [Fact]
    public async Task GetAsync_CalculatesSearchTotalsOrderSharePositionAndTopQueries()
    {
        var facts = new SearchFacts(
        [
            new(From, Marketplace.Wb, "куртка зимняя", ProductA, "wb-1", "WB-A", "Куртка", "Одежда",
                3, 100, 10, 1, 2000m),
            new(From, Marketplace.Wb, "куртка зимняя", ProductA, "wb-1", "WB-A", "Куртка", "Одежда",
                5, 50, 5, 1, 2000m),
            new(From, Marketplace.Ozon, "кружка", ProductB, "oz-2", "OZ-B", "Кружка", "Посуда",
                7, 50, 5, 0, 0m),
            new(To, Marketplace.Ozon, "кружка керамическая", ProductB, "oz-2", "OZ-B", "Кружка", "Посуда",
                null, 100, 10, 1, 1000m),
            new(PreviousDay, Marketplace.Wb, "куртка зимняя", ProductA, "wb-1", "WB-A", "Куртка", "Одежда",
                4, 20, 2, 1, 900m),
        ]);
        var metrics = BuildMetricsFacts();
        var service = new SearchMetricsService(
            new FakeSearchRepository(facts),
            new FakeMetricsRepository(metrics));

        var result = await service.GetAsync(
            new SearchQuery(From, To, null, null, null),
            CancellationToken.None);

        Assert.Equal(3, result.Current.UniqueQueries);
        Assert.Equal(300, result.Current.Impressions);
        Assert.Equal(30, result.Current.Clicks);
        Assert.Equal(3, result.Current.Orders);
        Assert.Equal(5000m, result.Current.Revenue);
        Assert.Equal(10m, result.Current.CtrPercent);
        Assert.Equal(10m, result.Current.ClickToOrderPercent);
        Assert.Equal(75m, result.Current.OrderSharePercent);
        Assert.Equal(4.50m, result.Current.AveragePosition);

        Assert.Equal(1, result.Previous.UniqueQueries);
        Assert.Equal(50m, result.Previous.OrderSharePercent);
        Assert.Equal(50m, result.Previous.ClickToOrderPercent);

        Assert.Equal(2, result.Series.Count);
        Assert.Equal(200, result.Series[0].Impressions);
        Assert.Equal(4000m, result.Series[0].Revenue);
        Assert.Equal(100, result.Series[1].Impressions);

        Assert.Equal(3, result.TopQueries.Count);
        Assert.Equal("куртка зимняя", result.TopQueries[0].QueryText);
        Assert.Equal(150, result.TopQueries[0].Impressions);
        Assert.Equal(2, result.TopQueries[0].Orders);
        Assert.Equal(3.67m, result.TopQueries[0].AveragePosition);
        Assert.Equal("кружка керамическая", result.TopQueries[1].QueryText);

        Assert.Equal(2, result.BySku.Count);
        Assert.Equal(ProductA, result.BySku[0].ProductId);
        Assert.Equal(2, result.BySku[0].Metrics.Orders);
        Assert.Equal(ProductB, result.BySku[1].ProductId);
        Assert.Equal(150, result.BySku[1].Metrics.Impressions);
        Assert.Equal(7m, result.BySku[1].Metrics.AveragePosition);
        Assert.Contains("Посуда", result.Categories);
    }

    [Fact]
    public async Task GetAsync_AppliesMarketplaceAndSkuFiltersToOrderShare()
    {
        var facts = new SearchFacts(
        [
            new(From, Marketplace.Wb, "куртка", ProductA, "wb-1", "WB-A", "Куртка", "Одежда",
                3, 100, 10, 1, 2000m),
            new(From, Marketplace.Ozon, "кружка", ProductB, "oz-2", "OZ-B", "Кружка", "Посуда",
                5, 50, 5, 1, 1000m),
        ]);
        var service = new SearchMetricsService(
            new FakeSearchRepository(facts),
            new FakeMetricsRepository(BuildMetricsFacts()));

        var ozon = await service.GetAsync(
            new SearchQuery(From, To, Marketplace.Ozon, null, null),
            CancellationToken.None);
        var sku = await service.GetAsync(
            new SearchQuery(From, To, null, null, "wb-1"),
            CancellationToken.None);
        var empty = await service.GetAsync(
            new SearchQuery(From, To, null, "Нет категории", null),
            CancellationToken.None);

        Assert.Equal(1, ozon.Current.UniqueQueries);
        Assert.Equal(50m, ozon.Current.OrderSharePercent);
        Assert.Equal(1, sku.Current.UniqueQueries);
        Assert.Equal(50m, sku.Current.OrderSharePercent);
        Assert.Equal(0, empty.Current.UniqueQueries);
        Assert.Null(empty.Current.CtrPercent);
        Assert.Null(empty.Current.OrderSharePercent);
    }

    private static MetricsFacts BuildMetricsFacts()
    {
        ProductFact[] products =
        [
            new(ProductA, Marketplace.Wb, "wb-1", "WB-A", "Куртка", "Одежда"),
            new(ProductB, Marketplace.Ozon, "oz-2", "OZ-B", "Кружка", "Посуда"),
        ];
        OrderLineFact[] orders =
        [
            Order("o1", Marketplace.Wb, ProductA, "WB-A", new DateOnly(2026, 12, 10)),
            Order("o2", Marketplace.Wb, ProductA, "WB-A", new DateOnly(2026, 12, 11)),
            Order("o3", Marketplace.Ozon, ProductB, "OZ-B", new DateOnly(2026, 12, 10)),
            Order("o4", Marketplace.Ozon, ProductB, "OZ-B", new DateOnly(2026, 12, 11)),
            Order("p1", Marketplace.Wb, ProductA, "WB-A", new DateOnly(2026, 12, 9)),
            Order("p2", Marketplace.Ozon, ProductB, "OZ-B", new DateOnly(2026, 12, 9)),
        ];
        return new MetricsFacts(orders, [], products, []);
    }

    private static OrderLineFact Order(
        string number,
        Marketplace marketplace,
        Guid productId,
        string vendorCode,
        DateOnly day)
        => new(
            MoscowTime.DayStartUtc(day).AddHours(9),
            1000m,
            1,
            false,
            number,
            marketplace,
            productId,
            vendorCode);

    private sealed class FakeSearchRepository(SearchFacts facts) : ISearchRepository
    {
        public Task<SearchFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }

    private sealed class FakeMetricsRepository(MetricsFacts facts) : IMetricsRepository
    {
        public Task<MetricsFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }
}
