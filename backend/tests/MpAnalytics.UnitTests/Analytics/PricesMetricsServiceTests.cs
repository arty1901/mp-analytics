using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Analytics;

public sealed class PricesMetricsServiceTests
{
    private static readonly DateOnly From = new(2026, 12, 10);
    private static readonly DateOnly To = new(2026, 12, 11);
    private static readonly Guid ProductA = Guid.CreateVersion7();
    private static readonly Guid ProductB = Guid.CreateVersion7();

    [Fact]
    public async Task GetAsync_CalculatesCompetitorIndexesStatusesTotalsAndSeries()
    {
        var service = new PricesMetricsService(new FakePricesRepository(BuildFacts()));

        var result = await service.GetAsync(
            new PricesQuery(From, To, null, null, null),
            CancellationToken.None);

        Assert.True(result.CompetitorDataAvailable);
        Assert.Equal(4, result.Totals.ProductsCount);
        Assert.Equal(3, result.Totals.ProductsWithCompetitorData);
        Assert.Equal(4, result.Totals.ProductsWithOwnPrice);
        Assert.Equal(522.50m, result.Totals.AverageOwnPrice);
        Assert.Equal(10m, result.Totals.AverageDiscountPercent);
        Assert.Equal(383.33m, result.Totals.AverageCompetitorPrice);
        Assert.Equal(92.59m, result.Totals.AveragePriceIndexPercent);
        Assert.Equal(1, result.Totals.CheaperCount);
        Assert.Equal(1, result.Totals.EqualCount);
        Assert.Equal(1, result.Totals.MoreExpensiveCount);
        Assert.Equal(["Competitor 1", "Competitor 2"], result.Competitors);
        Assert.Contains("Одежда", result.Categories);
        Assert.Contains("Посуда", result.Categories);

        Assert.Equal(4, result.Products.Count);
        var wb = Assert.Single(result.Products, row => row.VendorCode == "WB-A");
        Assert.Equal(990m, wb.OwnPrice);
        Assert.Equal(1100m, wb.PriceBeforeDiscount);
        Assert.Equal(10m, wb.DiscountPercent);
        Assert.Equal(PriceStatuses.NoData, wb.Status);
        Assert.Null(wb.PriceIndexPercent);
        var ozonB = Assert.Single(result.Products, row => row.VendorCode == "OZ-B");
        Assert.Equal(500m, ozonB.OwnPrice);
        Assert.Equal(400m, ozonB.CompetitorMinPrice);
        Assert.Equal(450m, ozonB.CompetitorAveragePrice);
        Assert.Equal(500m, ozonB.CompetitorMaxPrice);
        Assert.Equal("Competitor 1", ozonB.CheapestCompetitorName);
        Assert.Equal(111.11m, ozonB.PriceIndexPercent);
        Assert.Equal(PriceStatuses.MoreExpensive, ozonB.Status);
        Assert.Equal(2, ozonB.CompetitorCount);
        var ozonC = Assert.Single(result.Products, row => row.VendorCode == "OZ-C");
        Assert.Equal(PriceStatuses.Cheaper, ozonC.Status);
        Assert.Equal(66.67m, ozonC.PriceIndexPercent);
        var ozonD = Assert.Single(result.Products, row => row.VendorCode == "OZ-D");
        Assert.Equal(PriceStatuses.Equal, ozonD.Status);
        Assert.Equal(100m, ozonD.PriceIndexPercent);

        var firstDay = result.Series[0];
        Assert.Equal(From, firstDay.Date);
        Assert.Equal(600m, firstDay.AverageOwnPrice);
        Assert.Equal(700m, firstDay.AverageCompetitorPrice);
        Assert.Equal(1, firstDay.ProductsCount);
        var secondDay = result.Series[1];
        Assert.Equal(400m, secondDay.AverageOwnPrice);
        Assert.Equal(400m, secondDay.AverageCompetitorPrice);
        Assert.Equal(3, secondDay.ProductsCount);
    }

    [Fact]
    public async Task GetAsync_WbWithoutCompetitorsAndFiltersBehaveHonestly()
    {
        var service = new PricesMetricsService(new FakePricesRepository(BuildFacts()));

        var wb = await service.GetAsync(
            new PricesQuery(From, To, Marketplace.Wb, null, null),
            CancellationToken.None);
        var category = await service.GetAsync(
            new PricesQuery(From, To, null, "Посуда", null),
            CancellationToken.None);
        var sku = await service.GetAsync(
            new PricesQuery(From, To, null, null, "oz-c"),
            CancellationToken.None);
        var empty = await new PricesMetricsService(
                new FakePricesRepository(new PricesFacts([], [])))
            .GetAsync(new PricesQuery(From, To, null, null, null), CancellationToken.None);

        Assert.False(wb.CompetitorDataAvailable);
        Assert.Single(wb.Products);
        Assert.Equal(PriceStatuses.NoData, wb.Products[0].Status);
        Assert.Equal(2, wb.Series.Count);
        Assert.Equal(900m, wb.Series[0].AverageOwnPrice);
        Assert.Null(wb.Series[0].AverageCompetitorPrice);
        Assert.Equal(990m, wb.Series[1].AverageOwnPrice);
        Assert.All(wb.Products, row => Assert.Null(row.PriceIndexPercent));

        Assert.Single(category.Products);
        Assert.Equal("OZ-B", category.Products[0].VendorCode);
        Assert.Equal(0, category.Totals.CheaperCount);
        Assert.Single(sku.Products);
        Assert.Equal("OZ-C", sku.Products[0].VendorCode);
        Assert.Equal(0, empty.Totals.ProductsCount);
        Assert.Null(empty.Totals.AverageOwnPrice);
        Assert.Null(empty.Totals.AverageCompetitorPrice);
        Assert.False(empty.CompetitorDataAvailable);
    }

    private static PricesFacts BuildFacts()
    {
        PriceSnapshotFact[] snapshots =
        [
            new(Time(From, 10), Marketplace.Wb, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 1000m, 10m, 900m),
            new(Time(To, 10), Marketplace.Wb, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 1100m, 10m, 990m),
        ];
        Guid productB = ProductB;
        CompetitorPriceFact[] competitors =
        [
            new(From, Marketplace.Ozon, productB, "oz-2", "OZ-B", "Кружка", "Посуда", "Competitor 1", 600m, 700m),
            new(To, Marketplace.Ozon, productB, "oz-2", "OZ-B", "Кружка", "Посуда", "Competitor 1", 500m, 400m),
            new(To, Marketplace.Ozon, productB, "oz-2", "OZ-B", "Кружка", "Посуда", "Competitor 2", 500m, 500m),
            new(To, Marketplace.Ozon, null, "oz-3", "OZ-C", "Плед", "Дом", "Competitor 1", 200m, 300m),
            new(To, Marketplace.Ozon, null, "oz-4", "OZ-D", "Лампа", "Дом", "Competitor 2", 400m, 400m),
        ];
        return new PricesFacts(snapshots, competitors);
    }

    private static DateTimeOffset Time(DateOnly day, int hour)
        => MoscowTime.DayStartUtc(day).AddHours(hour - 3);

    private sealed class FakePricesRepository(PricesFacts facts) : IPricesRepository
    {
        public Task<PricesFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }
}
