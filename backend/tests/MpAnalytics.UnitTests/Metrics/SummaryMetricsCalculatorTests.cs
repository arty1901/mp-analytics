using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Metrics;

public sealed class SummaryMetricsCalculatorTests
{
    private static readonly Guid ProductWbA = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid ProductWbB = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid ProductOzonA = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid ProductOzonNoSku = Guid.Parse("00000000-0000-0000-0000-000000000004");
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 2);
    private static readonly DateOnly PreviousFrom = new(2026, 11, 29);
    private static readonly DateOnly PreviousTo = new(2026, 11, 30);

    [Fact]
    public void Calculate_ComputesPnlMetricsByMarketplaceSkuCategoryAndDay()
    {
        var facts = BuildFacts();

        var result = SummaryMetricsCalculator.Calculate(
            facts,
            From,
            To,
            PreviousFrom,
            PreviousTo,
            marketplace: null);

        Assert.Equal(From, result.From);
        Assert.Equal(To, result.To);
        Assert.Equal(PreviousFrom, result.PreviousFrom);
        Assert.Equal(PreviousTo, result.PreviousTo);

        AssertPnl(
            result.Current,
            new PnlExpectation(
                GmvOrdered: 3900m,
                GmvBought: 3700m,
                Orders: 3,
                Buyouts: 5,
                Cancellations: 1,
                Returns: 1,
                UnitsOrdered: 6,
                UnitsBought: 6,
                AverageCheck: 1300m,
                Cogs: 720m,
                GrossProfit: 2980m,
                GrossMarginPercent: 80.54m,
                UnitsWithoutCost: 1,
                CogsComplete: false));

        AssertPnl(
            result.Previous,
            new PnlExpectation(
                GmvOrdered: 700m,
                GmvBought: 700m,
                Orders: 1,
                Buyouts: 1,
                Cancellations: 0,
                Returns: 0,
                UnitsOrdered: 1,
                UnitsBought: 1,
                AverageCheck: 700m,
                Cogs: 115m,
                GrossProfit: 585m,
                GrossMarginPercent: 83.57m,
                UnitsWithoutCost: 0,
                CogsComplete: true));

        Assert.Equal(2, result.ByMarketplace.Count);
        var wb = Assert.Single(result.ByMarketplace, row => row.Marketplace == Marketplace.Wb);
        AssertPnl(
            wb.Metrics,
            new PnlExpectation(
                GmvOrdered: 2300m,
                GmvBought: 1800m,
                Orders: 2,
                Buyouts: 3,
                Cancellations: 1,
                Returns: 1,
                UnitsOrdered: 4,
                UnitsBought: 3,
                AverageCheck: 1150m,
                Cogs: 450m,
                GrossProfit: 1350m,
                GrossMarginPercent: 75.00m,
                UnitsWithoutCost: 0,
                CogsComplete: true));
        var ozon = Assert.Single(result.ByMarketplace, row => row.Marketplace == Marketplace.Ozon);
        AssertPnl(
            ozon.Metrics,
            new PnlExpectation(
                GmvOrdered: 1600m,
                GmvBought: 1900m,
                Orders: 1,
                Buyouts: 2,
                Cancellations: 0,
                Returns: 0,
                UnitsOrdered: 2,
                UnitsBought: 3,
                AverageCheck: 1600m,
                Cogs: 270m,
                GrossProfit: 1630m,
                GrossMarginPercent: 85.79m,
                UnitsWithoutCost: 1,
                CogsComplete: false));

        Assert.Equal(2, result.Series.Count);
        var day1 = result.Series[0];
        Assert.Equal(new DateOnly(2026, 12, 1), day1.Date);
        Assert.Equal(1500m, day1.GmvOrdered);
        Assert.Equal(500m, day1.GmvBought);
        Assert.Equal(1, day1.Orders);
        Assert.Equal(1, day1.Buyouts);
        Assert.Equal(0, day1.Cancellations);
        Assert.Equal(0, day1.Returns);
        Assert.Equal(3, day1.UnitsOrdered);
        Assert.Equal(1, day1.UnitsBought);
        Assert.Equal(115m, day1.Cogs);
        Assert.Equal(385m, day1.GrossProfit);
        Assert.Equal(77.00m, day1.GrossMarginPercent);
        Assert.Equal(0, day1.UnitsWithoutCost);
        var day2 = result.Series[1];
        Assert.Equal(new DateOnly(2026, 12, 2), day2.Date);
        Assert.Equal(2400m, day2.GmvOrdered);
        Assert.Equal(3200m, day2.GmvBought);
        Assert.Equal(2, day2.Orders);
        Assert.Equal(4, day2.Buyouts);
        Assert.Equal(1, day2.Cancellations);
        Assert.Equal(1, day2.Returns);
        Assert.Equal(3, day2.UnitsOrdered);
        Assert.Equal(5, day2.UnitsBought);
        Assert.Equal(605m, day2.Cogs);
        Assert.Equal(2595m, day2.GrossProfit);
        Assert.Equal(81.09m, day2.GrossMarginPercent);
        Assert.Equal(1, day2.UnitsWithoutCost);

        Assert.Equal(
            [ProductOzonA, ProductWbA, ProductWbB, ProductOzonNoSku],
            result.BySku.Select(row => row.ProductId));
        var ozonSkuA = result.BySku[0];
        Assert.Equal(Marketplace.Ozon, ozonSkuA.Marketplace);
        Assert.Equal("SKU-A", ozonSkuA.VendorCode);
        Assert.Equal("Футболка A", ozonSkuA.Title);
        Assert.Equal("Футболки", ozonSkuA.Category);
        AssertPnl(ozonSkuA.Metrics, new PnlExpectation(
            1600m, 1600m, 1, 1, 0, 0, 2, 2, 1600m, 270m, 1330m, 83.13m, 0, true));
        var wbSkuA = result.BySku[1];
        Assert.Equal(Marketplace.Wb, wbSkuA.Marketplace);
        Assert.Equal("SKU-A", wbSkuA.VendorCode);
        AssertPnl(wbSkuA.Metrics, new PnlExpectation(
            1500m, 1000m, 1, 2, 0, 1, 3, 2, 1500m, 250m, 750m, 75.00m, 0, true));
        var wbSkuB = result.BySku[2];
        Assert.Equal("SKU-B", wbSkuB.VendorCode);
        Assert.Equal("Худи", wbSkuB.Category);
        AssertPnl(wbSkuB.Metrics, new PnlExpectation(
            800m, 800m, 1, 1, 1, 0, 1, 1, 800m, 200m, 600m, 75.00m, 0, true));
        var noSku = result.BySku[3];
        Assert.Equal(Marketplace.Ozon, noSku.Marketplace);
        Assert.Null(noSku.VendorCode);
        Assert.Null(noSku.Category);
        AssertPnl(noSku.Metrics, new PnlExpectation(
            0m, 300m, 0, 1, 0, 0, 0, 1, 0m, 0m, 300m, 100.00m, 1, false));

        Assert.Equal(
            ["Футболки", "Худи", "Без категории"],
            result.ByCategory.Select(row => row.Category));
        var tshirts = result.ByCategory[0];
        AssertPnl(tshirts.Metrics, new PnlExpectation(
            3100m, 2600m, 2, 3, 0, 1, 5, 4, 1550m, 520m, 2080m, 80.00m, 0, true));
        var hoodies = result.ByCategory[1];
        AssertPnl(hoodies.Metrics, new PnlExpectation(
            800m, 800m, 1, 1, 1, 0, 1, 1, 800m, 200m, 600m, 75.00m, 0, true));
        var uncategorized = result.ByCategory[2];
        AssertPnl(uncategorized.Metrics, new PnlExpectation(
            0m, 300m, 0, 1, 0, 0, 0, 1, 0m, 0m, 300m, 100.00m, 1, false));
    }

    [Fact]
    public void Calculate_FiltersByMarketplace()
    {
        var facts = BuildFacts();

        var result = SummaryMetricsCalculator.Calculate(
            facts,
            From,
            To,
            PreviousFrom,
            PreviousTo,
            Marketplace.Ozon);

        AssertPnl(result.Current, new PnlExpectation(
            1600m, 1900m, 1, 2, 0, 0, 2, 3, 1600m, 270m, 1630m, 85.79m, 1, false));
        AssertPnl(result.Previous, new PnlExpectation(
            0m, 0m, 0, 0, 0, 0, 0, 0, 0m, 0m, 0m, null, 0, true));
        var marketplace = Assert.Single(result.ByMarketplace);
        Assert.Equal(Marketplace.Ozon, marketplace.Marketplace);
        Assert.Equal([ProductOzonA, ProductOzonNoSku], result.BySku.Select(row => row.ProductId));
        Assert.Equal(["Футболки", "Без категории"], result.ByCategory.Select(row => row.Category));
        Assert.Equal(0m, result.Series[0].GmvBought);
        Assert.Equal(1900m, result.Series[1].GmvBought);
        Assert.Null(result.Series[0].GrossMarginPercent);
    }

    [Fact]
    public void Calculate_EmptyFacts_ReturnsZeroMetricsWithSeriesAndMarketplaces()
    {
        var facts = new MetricsFacts([], [], [], []);

        var result = SummaryMetricsCalculator.Calculate(
            facts,
            From,
            To,
            PreviousFrom,
            PreviousTo,
            marketplace: null);

        var zero = new PnlExpectation(
            0m, 0m, 0, 0, 0, 0, 0, 0, 0m, 0m, 0m, null, 0, true);
        AssertPnl(result.Current, zero);
        AssertPnl(result.Previous, zero);
        Assert.Equal(2, result.ByMarketplace.Count);
        Assert.All(result.ByMarketplace, row => AssertPnl(row.Metrics, zero));
        Assert.Equal(2, result.Series.Count);
        Assert.All(result.Series, point => Assert.Null(point.GrossMarginPercent));
        Assert.Empty(result.BySku);
        Assert.Empty(result.ByCategory);
    }

    [Fact]
    public void Calculate_StornoWithoutCost_DoesNotIncreaseUnitsWithoutCost()
    {
        var facts = new MetricsFacts(
            [],
            [
                new SaleLineFact(
                    new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero),
                    300m,
                    1,
                    false,
                    Marketplace.Ozon,
                    ProductOzonNoSku,
                    null),
                new SaleLineFact(
                    new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero),
                    -300m,
                    -1,
                    true,
                    Marketplace.Ozon,
                    ProductOzonNoSku,
                    null),
            ],
            [],
            []);

        var result = SummaryMetricsCalculator.Calculate(
            facts,
            From,
            From,
            PreviousFrom,
            PreviousFrom,
            marketplace: null);

        AssertPnl(result.Current, new PnlExpectation(
            0m, 0m, 0, 1, 0, 1, 0, 0, 0m, 0m, 0m, null, 1, false));
    }

    [Fact]
    public void Calculate_RoundsAverageCheckAndMarginToTwoDecimals()
    {
        var product = Guid.NewGuid();
        var facts = new MetricsFacts(
            [
                new OrderLineFact(
                    new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero),
                    1000m / 3m,
                    1,
                    false,
                    "A-1",
                    Marketplace.Wb,
                    product,
                    "SKU"),
                new OrderLineFact(
                    new DateTimeOffset(2026, 12, 1, 10, 1, 0, TimeSpan.Zero),
                    1000m / 3m,
                    1,
                    false,
                    "A-2",
                    Marketplace.Wb,
                    product,
                    "SKU"),
                new OrderLineFact(
                    new DateTimeOffset(2026, 12, 1, 10, 2, 0, TimeSpan.Zero),
                    1000m / 3m,
                    1,
                    false,
                    "A-3",
                    Marketplace.Wb,
                    product,
                    "SKU"),
            ],
            [
                new SaleLineFact(
                    new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
                    1000m,
                    3,
                    false,
                    Marketplace.Wb,
                    product,
                    "SKU"),
            ],
            [],
            []);

        var result = SummaryMetricsCalculator.Calculate(
            facts,
            From,
            From,
            PreviousFrom,
            PreviousFrom,
            marketplace: null);

        Assert.Equal(333.33m, result.Current.AverageCheck);
        Assert.Equal(1000m, result.Current.GmvBought);
        Assert.Equal(100.00m, result.Current.GrossMarginPercent);
    }

    [Fact]
    public void Calculate_NullSaleVendorCode_FallsBackToProductVendorCodeForCogs()
    {
        var product = Guid.NewGuid();
        var facts = new MetricsFacts(
            [
                new OrderLineFact(
                    new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero),
                    1000m,
                    1,
                    false,
                    "A-1",
                    Marketplace.Wb,
                    product,
                    null),
            ],
            [
                new SaleLineFact(
                    new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
                    1000m,
                    1,
                    false,
                    Marketplace.Wb,
                    product,
                    null),
            ],
            [new ProductFact(product, Marketplace.Wb, "wb-1", "SKU-A", "Футболка", "Одежда")],
            [new CostFact("SKU-A", new DateOnly(2026, 11, 1), 400m, 0m, 0m)]);

        var result = SummaryMetricsCalculator.Calculate(
            facts,
            From,
            From,
            PreviousFrom,
            PreviousFrom,
            marketplace: null);

        Assert.Equal(400m, result.Current.Cogs);
        Assert.Equal(0, result.Current.UnitsWithoutCost);
    }

    [Fact]
    public void Calculate_FullYear_KeepsSeriesAndTotalsConsistent()
    {
        var from = new DateOnly(2026, 1, 1);
        var to = new DateOnly(2026, 12, 31);
        var previousFrom = new DateOnly(2025, 1, 1);
        var previousTo = new DateOnly(2025, 12, 31);
        var product = Guid.NewGuid();
        var days = to.DayNumber - from.DayNumber + 1;
        var orders = new List<OrderLineFact>();
        var sales = new List<SaleLineFact>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var orderedAt = new DateTimeOffset(day.ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(3))
                .ToUniversalTime();
            var orderNumber = $"ORDER-{day:yyyyMMdd}";
            orders.Add(new OrderLineFact(
                orderedAt,
                100m,
                1,
                false,
                orderNumber,
                Marketplace.Wb,
                product,
                "SKU"));
            orders.Add(new OrderLineFact(
                orderedAt.AddHours(1),
                50m,
                1,
                false,
                orderNumber,
                Marketplace.Wb,
                product,
                "SKU"));
            sales.Add(new SaleLineFact(
                orderedAt.AddHours(2),
                100m,
                1,
                false,
                Marketplace.Wb,
                product,
                "SKU"));
        }

        var facts = new MetricsFacts(
            orders,
            sales,
            [new ProductFact(product, Marketplace.Wb, "1", "SKU", "Title", "Category")],
            [new CostFact("SKU", new DateOnly(2025, 1, 1), 40m, 0m, 0m)]);

        var result = SummaryMetricsCalculator.Calculate(
            facts,
            from,
            to,
            previousFrom,
            previousTo,
            marketplace: null);

        Assert.Equal(days, result.Series.Count);
        Assert.Equal(days, result.Current.Orders);
        Assert.Equal(days * 150m, result.Current.GmvOrdered);
        Assert.Equal(days * 100m, result.Current.GmvBought);
        Assert.Equal(days * 40m, result.Current.Cogs);
        Assert.Equal(days * 60m, result.Current.GrossProfit);
        Assert.Equal(result.Current.GmvOrdered, result.Series.Sum(point => point.GmvOrdered));
        Assert.Equal(result.Current.GmvBought, result.Series.Sum(point => point.GmvBought));
        Assert.Equal(result.Current.Cogs, result.Series.Sum(point => point.Cogs));
        var sku = Assert.Single(result.BySku);
        Assert.Equal(result.Current, sku.Metrics);
    }

    private static MetricsFacts BuildFacts()
    {
        var facts = new MetricsFacts(
            OrderLines:
            [
                new OrderLineFact(Utc(2026, 12, 1, 10), 1000m, 2, false, "W1", Marketplace.Wb, ProductWbA, "SKU-A"),
                new OrderLineFact(Utc(2026, 12, 1, 11), 500m, 1, false, "W1", Marketplace.Wb, ProductWbA, "SKU-A"),
                new OrderLineFact(Utc(2026, 12, 2, 10), 800m, 1, true, "W2", Marketplace.Wb, ProductWbB, "SKU-B"),
                new OrderLineFact(Utc(2026, 12, 2, 22, 30), 999m, 1, false, "W3", Marketplace.Wb, ProductWbA, "SKU-A"),
                new OrderLineFact(Utc(2026, 12, 2, 5), 1600m, 2, false, "O1", Marketplace.Ozon, ProductOzonA, "SKU-A"),
                new OrderLineFact(Utc(2026, 11, 30, 10), 700m, 1, false, "WP1", Marketplace.Wb, ProductWbA, "SKU-A"),
            ],
            SaleLines:
            [
                new SaleLineFact(Utc(2026, 12, 1, 10), 500m, 1, false, Marketplace.Wb, ProductWbA, "SKU-A"),
                new SaleLineFact(Utc(2026, 12, 2, 10), 1000m, 2, false, Marketplace.Wb, ProductWbA, "SKU-A"),
                new SaleLineFact(Utc(2026, 12, 2, 11), -500m, -1, true, Marketplace.Wb, ProductWbA, "SKU-A"),
                new SaleLineFact(Utc(2026, 12, 2, 6), 1600m, 2, false, Marketplace.Ozon, ProductOzonA, "SKU-A"),
                new SaleLineFact(Utc(2026, 12, 2, 7), 300m, 1, false, Marketplace.Ozon, ProductOzonNoSku, null),
                new SaleLineFact(Utc(2026, 12, 2, 8), 800m, 1, false, Marketplace.Wb, ProductWbB, "SKU-B"),
                new SaleLineFact(Utc(2026, 12, 2, 22, 30), 999m, 1, false, Marketplace.Wb, ProductWbA, "SKU-A"),
                new SaleLineFact(Utc(2026, 11, 30, 10), 700m, 1, false, Marketplace.Wb, ProductWbA, "SKU-A"),
            ],
            Products:
            [
                new ProductFact(ProductWbA, Marketplace.Wb, "100001", "SKU-A", "Футболка A", "Футболки"),
                new ProductFact(ProductWbB, Marketplace.Wb, "100002", "SKU-B", "Худи B", "Худи"),
                new ProductFact(ProductOzonA, Marketplace.Ozon, "300001", "SKU-A", "Футболка A", "Футболки"),
                new ProductFact(ProductOzonNoSku, Marketplace.Ozon, "300004", null, null, null),
            ],
            Costs:
            [
                new CostFact("SKU-A", new DateOnly(2026, 11, 1), 100m, 10m, 5m),
                new CostFact("SKU-A", new DateOnly(2026, 12, 2), 120m, 10m, 5m),
                new CostFact("SKU-B", new DateOnly(2026, 12, 1), 200m, 0m, 0m),
            ]);

        return facts;
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute = 0)
        => new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    private static void AssertPnl(PnlMetrics actual, PnlExpectation expected)
    {
        Assert.Equal(expected.GmvOrdered, actual.GmvOrdered);
        Assert.Equal(expected.GmvBought, actual.GmvBought);
        Assert.Equal(expected.Orders, actual.Orders);
        Assert.Equal(expected.Buyouts, actual.Buyouts);
        Assert.Equal(expected.Cancellations, actual.Cancellations);
        Assert.Equal(expected.Returns, actual.Returns);
        Assert.Equal(expected.UnitsOrdered, actual.UnitsOrdered);
        Assert.Equal(expected.UnitsBought, actual.UnitsBought);
        Assert.Equal(expected.AverageCheck, actual.AverageCheck);
        Assert.Equal(expected.Cogs, actual.Cogs);
        Assert.Equal(expected.GrossProfit, actual.GrossProfit);
        Assert.Equal(expected.GrossMarginPercent, actual.GrossMarginPercent);
        Assert.Equal(expected.UnitsWithoutCost, actual.UnitsWithoutCost);
        Assert.Equal(expected.CogsComplete, actual.CogsComplete);
    }

    private sealed record PnlExpectation(
        decimal GmvOrdered,
        decimal GmvBought,
        int Orders,
        int Buyouts,
        int Cancellations,
        int Returns,
        int UnitsOrdered,
        int UnitsBought,
        decimal AverageCheck,
        decimal Cogs,
        decimal GrossProfit,
        decimal? GrossMarginPercent,
        int UnitsWithoutCost,
        bool CogsComplete);
}
