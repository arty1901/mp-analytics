using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Metrics;

public sealed class AssortmentMetricsCalculatorTests
{
    private static readonly DateOnly From = new(2024, 3, 1);
    private static readonly DateOnly To = new(2024, 3, 4);
    private static readonly DateTimeOffset CreatedOld = Utc(2024, 2, 1);
    private static readonly AssortmentOptions DefaultOptions = new();

    [Fact]
    public void Calculate_ClassifiesAbcXyzAndComputesSharesAndFlags()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var p4 = Guid.NewGuid();
        var p5 = Guid.NewGuid();
        var facts = BuildFacts(p1, p2, p3, p4, p5);

        var result = AssortmentMetricsCalculator.Calculate(
            facts,
            From,
            To,
            marketplace: null,
            category: null,
            sku: null,
            DefaultOptions);

        Assert.Equal(5, result.ProductCount);
        Assert.Equal(3400m, result.GmvBought);
        Assert.Equal(1350m, result.Cogs);
        Assert.Equal(2050m, result.GrossProfit);
        Assert.Equal(60.29m, result.GrossMarginPercent);
        Assert.Equal(7, result.UnitsWithoutCost);
        Assert.False(result.CogsComplete);
        Assert.Equal(new AbcCounts(3, 1, 1), result.AbcRevenueCounts);
        Assert.Equal(new AbcCounts(2, 1, 2), result.AbcProfitCounts);
        Assert.Equal(new XyzCounts(1, 1, 3), result.XyzCounts);
        Assert.Equal(1, result.DeadStockCount);
        Assert.Equal(1, result.NewCount);
        Assert.Equal(["Кепки", "Термо", "Футболки"], result.Categories);

        var a = result.BySku.Single(row => row.ProductId == p1);
        Assert.Equal(1500m, a.GmvBought);
        Assert.Equal(400m, a.Cogs);
        Assert.Equal(1100m, a.GrossProfit);
        Assert.Equal(73.33m, a.GrossMarginPercent);
        Assert.Equal(44.12m, a.GmvSharePercent);
        Assert.Equal(53.66m, a.GrossProfitSharePercent);
        Assert.Equal(AbcClass.A, a.AbcRevenue);
        Assert.Equal(AbcClass.A, a.AbcProfit);
        Assert.Equal(XyzClass.X, a.Xyz);
        Assert.Equal(0.00m, a.CoefficientOfVariationPercent);
        Assert.Equal(10, a.LatestStock);
        Assert.False(a.DeadStock);
        Assert.False(a.IsNew);

        var b = result.BySku.Single(row => row.ProductId == p2);
        Assert.Equal(200m, b.GmvBought);
        Assert.Equal(50m, b.Cogs);
        Assert.Equal(150m, b.GrossProfit);
        Assert.Equal(1, b.UnitsBought);
        Assert.Equal(AbcClass.B, b.AbcRevenue);
        Assert.Equal(AbcClass.B, b.AbcProfit);
        Assert.Equal(XyzClass.Z, b.Xyz);
        Assert.True(b.IsNew);
        Assert.False(b.DeadStock);
        Assert.True(b.CogsComplete);

        var c = result.BySku.Single(row => row.ProductId == p3);
        Assert.Equal(0m, c.GmvBought);
        Assert.Null(c.GrossMarginPercent);
        Assert.Equal(AbcClass.C, c.AbcRevenue);
        Assert.Equal(AbcClass.C, c.AbcProfit);
        Assert.Equal(XyzClass.Z, c.Xyz);
        Assert.Null(c.CoefficientOfVariationPercent);
        Assert.True(c.DeadStock);
        Assert.Equal(7, c.LatestStock);

        var d = result.BySku.Single(row => row.ProductId == p4);
        Assert.Equal(AbcClass.A, d.AbcRevenue);
        Assert.Equal(AbcClass.C, d.AbcProfit);
        Assert.Equal(10.00m, d.GrossMarginPercent);
        Assert.Equal(XyzClass.Z, d.Xyz);
        Assert.Equal(1000m, d.GmvBought);
        Assert.Equal(900m, d.Cogs);
        Assert.Equal(100m, d.GrossProfit);

        var e = result.BySku.Single(row => row.ProductId == p5);
        Assert.Equal(700m, e.GmvBought);
        Assert.Equal(0m, e.Cogs);
        Assert.Equal(700m, e.GrossProfit);
        Assert.Equal(100.00m, e.GrossMarginPercent);
        Assert.Equal(7, e.UnitsWithoutCost);
        Assert.False(e.CogsComplete);
        Assert.Equal(AbcClass.A, e.AbcRevenue);
        Assert.Equal(AbcClass.A, e.AbcProfit);
        Assert.Equal(XyzClass.Y, e.Xyz);
        Assert.Equal(24.74m, e.CoefficientOfVariationPercent);

        Assert.Equal(4, result.Series.Count);
        Assert.Equal(new AssortmentDailyPoint(From, 1575m, 575m, 4), result.Series[0]);
        Assert.Equal(new AssortmentDailyPoint(From.AddDays(1), 975m, 775m, 5), result.Series[1]);
        Assert.Equal(new AssortmentDailyPoint(From.AddDays(2), 475m, 375m, 2), result.Series[2]);
        Assert.Equal(new AssortmentDailyPoint(From.AddDays(3), 375m, 325m, 2), result.Series[3]);
    }

    [Fact]
    public void Calculate_AppliesCategorySkuAndMarketplaceFilters()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var p4 = Guid.NewGuid();
        var p5 = Guid.NewGuid();
        var facts = BuildFacts(p1, p2, p3, p4, p5);

        var categoryResult = AssortmentMetricsCalculator.Calculate(
            facts,
            From,
            To,
            marketplace: null,
            category: "футболки",
            sku: null,
            DefaultOptions);
        Assert.Equal(1, categoryResult.ProductCount);
        Assert.Equal([p1], categoryResult.BySku.Select(row => row.ProductId).ToArray());
        Assert.Equal(1500m, categoryResult.GmvBought);
        Assert.Equal(new AbcCounts(1, 0, 0), categoryResult.AbcRevenueCounts);

        var skuResult = AssortmentMetricsCalculator.Calculate(
            facts,
            From,
            To,
            marketplace: null,
            category: null,
            sku: " sku-d ",
            DefaultOptions);
        var only = Assert.Single(skuResult.BySku);
        Assert.Equal(p4, only.ProductId);
        Assert.Equal(AbcClass.A, only.AbcRevenue);
        Assert.Equal(1000m, skuResult.GmvBought);
        Assert.Equal(3, skuResult.Categories.Count);

        var ozonResult = AssortmentMetricsCalculator.Calculate(
            facts,
            From,
            To,
            Marketplace.Ozon,
            category: null,
            sku: null,
            DefaultOptions);
        Assert.Equal(2, ozonResult.ProductCount);
        Assert.Equal(1700m, ozonResult.GmvBought);
        Assert.Equal([p4, p5], ozonResult.BySku.Select(row => row.ProductId).ToArray());
    }

    [Fact]
    public void Calculate_EmptyFacts_ReturnsZeroedResultAndDailySeries()
    {
        var result = AssortmentMetricsCalculator.Calculate(
            new AssortmentFacts([], [], [], []),
            From,
            To,
            marketplace: null,
            category: null,
            sku: null,
            DefaultOptions);

        Assert.Equal(0, result.ProductCount);
        Assert.Equal(0m, result.GmvBought);
        Assert.Null(result.GrossMarginPercent);
        Assert.True(result.CogsComplete);
        Assert.Equal(new AbcCounts(0, 0, 0), result.AbcRevenueCounts);
        Assert.Equal(new XyzCounts(0, 0, 0), result.XyzCounts);
        Assert.Empty(result.BySku);
        Assert.Empty(result.Categories);
        Assert.Equal(4, result.Series.Count);
        Assert.All(result.Series, point =>
        {
            Assert.Equal(0m, point.GmvBought);
            Assert.Equal(0m, point.GrossProfit);
            Assert.Equal(0, point.UnitsBought);
        });
    }

    private static AssortmentFacts BuildFacts(
        Guid p1,
        Guid p2,
        Guid p3,
        Guid p4,
        Guid p5)
    {
        AssortmentProductFact[] products =
        [
            new(p1, Marketplace.Wb, "SKU-A", "Футболка", "Футболки", CreatedOld),
            new(p2, Marketplace.Wb, "SKU-B", "Кепка", "Кепки", Utc(2024, 3, 2)),
            new(p3, Marketplace.Wb, "SKU-C", "Шоппер", "Кепки", CreatedOld),
            new(p4, Marketplace.Ozon, "SKU-D", "Худи", "Кепки", CreatedOld),
            new(p5, Marketplace.Ozon, "SKU-E", "Термокружка", "Термо", CreatedOld),
        ];

        CostFact[] costs =
        [
            new("sku-a", new DateOnly(2024, 1, 1), 60m, 20m, 20m),
            new("SKU-B", new DateOnly(2024, 1, 1), 30m, 10m, 10m),
            new("SKU-D", new DateOnly(2024, 1, 1), 800m, 50m, 50m),
        ];

        var sales = new List<AssortmentSaleFact>();
        for (var day = 0; day < 4; day++)
        {
            sales.Add(Sale(p1, Marketplace.Wb, "SKU-A", From.AddDays(day), 1, 375m, isStorno: false));
        }

        sales.Add(Sale(p2, Marketplace.Wb, "SKU-B", From.AddDays(1), 2, 400m, isStorno: false));
        sales.Add(Sale(p2, Marketplace.Wb, "SKU-B", From.AddDays(3), -1, -200m, isStorno: true));
        sales.Add(Sale(p4, Marketplace.Ozon, "SKU-D", From, 1, 1000m, isStorno: false));
        var p5Units = new[] { 2, 2, 1, 2 };
        for (var day = 0; day < 4; day++)
        {
            sales.Add(Sale(
                p5,
                Marketplace.Ozon,
                "SKU-E",
                From.AddDays(day),
                p5Units[day],
                100m * p5Units[day],
                isStorno: false));
        }

        AssortmentStockFact[] stocks =
        [
            new(p1, 10),
            new(p2, 5),
            new(p3, 7),
            new(p4, 3),
            new(p5, 4),
        ];

        return new AssortmentFacts(products, sales, costs, stocks);
    }

    private static AssortmentSaleFact Sale(
        Guid productId,
        Marketplace marketplace,
        string sku,
        DateOnly day,
        int quantity,
        decimal finishedPrice,
        bool isStorno)
        => new(
            Utc(day.Year, day.Month, day.Day, 10),
            finishedPrice,
            quantity,
            isStorno,
            marketplace,
            productId,
            sku);

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0)
        => new(year, month, day, hour, 0, 0, TimeSpan.Zero);
}
