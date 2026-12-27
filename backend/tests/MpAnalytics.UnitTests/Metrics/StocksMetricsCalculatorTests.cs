using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Metrics;

public sealed class StocksMetricsCalculatorTests
{
    private static readonly DateOnly From = new(2024, 3, 1);
    private static readonly DateOnly To = new(2024, 3, 3);

    [Fact]
    public void Calculate_ComputesWarehouseOosDaysCoverTurnoverAndLostSales()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var p4 = Guid.NewGuid();
        var facts = BuildFacts(p1, p2, p3, p4);

        var result = StocksMetricsCalculator.Calculate(
            facts,
            From,
            To,
            marketplace: null,
            category: null,
            sku: null,
            warehouse: null);

        Assert.Equal(6, result.TotalStockUnits);
        Assert.Equal(500m, result.TotalStockValue);
        Assert.Equal(2, result.StockUnitsWithoutCost);
        Assert.Equal(4, result.SkuCount);
        Assert.Equal(0, result.ZeroStockSkuCount);
        Assert.Equal(2, result.TotalOosDays);
        Assert.Equal(0.67m, result.LostSalesUnits);
        Assert.Equal(200m, result.LostSalesEstimate);
        Assert.Equal(3, result.ObservedDays);
        Assert.Equal(Utc(2024, 3, 3, 20), result.LatestCapturedAt);
        Assert.Equal(["FBO", "Казань", "Коледино"], result.Warehouses);
        Assert.Equal(["Кепки", "Термо", "Футболки"], result.Categories);

        Assert.Equal(3, result.Series.Count);
        Assert.Equal(new StockDailyPoint(From, true, 8, 1), result.Series[0]);
        Assert.Equal(new StockDailyPoint(From.AddDays(1), true, 5, 1), result.Series[1]);
        Assert.Equal(new StockDailyPoint(From.AddDays(2), true, 6, 0), result.Series[2]);

        var row1 = result.BySku.Single(row => row.ProductId == p1);
        Assert.True(row1.StockKnown);
        Assert.Equal(3, row1.CurrentStock);
        Assert.Equal(300m, row1.StockValue);
        Assert.Equal(0, row1.StockUnitsWithoutCost);
        Assert.True(row1.CogsComplete);
        Assert.Equal(3.00m, row1.DaysOfCover);
        Assert.Equal(4.67m, row1.TurnoverDays);
        Assert.Equal(1.00m, row1.AvgDailySales);
        Assert.Equal(0, row1.OosDays);
        Assert.Equal(3, row1.ObservedDays);
        Assert.Equal(0m, row1.LostSalesUnits);
        Assert.Equal(0m, row1.LostSalesEstimate);
        Assert.Equal(1500m, row1.GmvBought);
        Assert.Equal(300m, row1.Cogs);
        var koledino = row1.Warehouses.Single(item => item.WarehouseName == "Коледино");
        Assert.Equal(new StockWarehouseBreakdown("Коледино", 3, 1, 3), koledino);
        var kazan = row1.Warehouses.Single(item => item.WarehouseName == "Казань");
        Assert.Equal(new StockWarehouseBreakdown("Казань", 0, 1, 3), kazan);

        var row2 = result.BySku.Single(row => row.ProductId == p2);
        Assert.True(row2.StockKnown);
        Assert.Equal(2, row2.CurrentStock);
        Assert.Equal(0m, row2.StockValue);
        Assert.Equal(2, row2.StockUnitsWithoutCost);
        Assert.False(row2.CogsComplete);
        Assert.Equal(6.00m, row2.DaysOfCover);
        Assert.Equal(2.00m, row2.TurnoverDays);
        Assert.Equal(0.33m, row2.AvgDailySales);
        Assert.Equal(2, row2.OosDays);
        Assert.Equal(3, row2.ObservedDays);
        Assert.Equal(0.67m, row2.LostSalesUnits);
        Assert.Equal(200m, row2.LostSalesEstimate);
        Assert.Equal(300m, row2.GmvBought);

        var row3 = result.BySku.Single(row => row.ProductId == p3);
        Assert.Equal(1, row3.CurrentStock);
        Assert.Equal(200m, row3.StockValue);
        Assert.Equal(1.50m, row3.DaysOfCover);
        Assert.Equal(1.50m, row3.TurnoverDays);
        Assert.Equal(0.67m, row3.AvgDailySales);
        Assert.Equal(0, row3.OosDays);
        Assert.Equal(200m, row3.GmvBought);
        Assert.Equal(400m, row3.Cogs);

        var row4 = result.BySku.Single(row => row.ProductId == p4);
        Assert.False(row4.StockKnown);
        Assert.Equal(0, row4.CurrentStock);
        Assert.Null(row4.DaysOfCover);
        Assert.Null(row4.TurnoverDays);
        Assert.Equal(0.33m, row4.AvgDailySales);
        Assert.Equal(0, row4.OosDays);
        Assert.Equal(0, row4.ObservedDays);
        Assert.Empty(row4.Warehouses);

        var koledinoSummary = result.ByWarehouse.Single(item => item.WarehouseName == "Коледино");
        Assert.Equal(new StockWarehouseSummary("Коледино", 5, 2, 0, 3, 3), koledinoSummary);
        var kazanSummary = result.ByWarehouse.Single(item => item.WarehouseName == "Казань");
        Assert.Equal(new StockWarehouseSummary("Казань", 0, 1, 1, 1, 3), kazanSummary);
        var fboSummary = result.ByWarehouse.Single(item => item.WarehouseName == "FBO");
        Assert.Equal(new StockWarehouseSummary("FBO", 1, 1, 0, 0, 3), fboSummary);
    }

    [Fact]
    public void Calculate_WarehouseFilter_NarrowsStockButKeepsSkuSales()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var p4 = Guid.NewGuid();
        var facts = BuildFacts(p1, p2, p3, p4);

        var result = StocksMetricsCalculator.Calculate(
            facts,
            From,
            To,
            marketplace: null,
            category: null,
            sku: null,
            warehouse: "Казань");

        Assert.Equal(0, result.TotalStockUnits);
        Assert.Equal(1, result.SkuCount);
        Assert.Equal(1, result.ZeroStockSkuCount);
        Assert.Equal(1, result.TotalOosDays);
        Assert.Equal(1m, result.LostSalesUnits);
        Assert.Equal(500m, result.LostSalesEstimate);
        var row = Assert.Single(result.BySku);
        Assert.Equal(p1, row.ProductId);
        Assert.Equal(0, row.CurrentStock);
        Assert.Equal(0.00m, row.DaysOfCover);
        Assert.Equal(2.00m, row.TurnoverDays);
        Assert.Equal(1, row.OosDays);
        Assert.Equal(3, row.ObservedDays);
        var breakdown = Assert.Single(row.Warehouses);
        Assert.Equal(new StockWarehouseBreakdown("Казань", 0, 1, 3), breakdown);
        Assert.Equal(3, result.Series.Count);
        Assert.Equal(new StockDailyPoint(From, true, 2, 0), result.Series[0]);
        Assert.Equal(new StockDailyPoint(From.AddDays(1), true, 4, 0), result.Series[1]);
        Assert.Equal(new StockDailyPoint(From.AddDays(2), true, 0, 1), result.Series[2]);
        Assert.Equal(["FBO", "Казань", "Коледино"], result.Warehouses);
    }

    [Fact]
    public void Calculate_UnobservedDays_AreNotCountedAsOos()
    {
        var productId = Guid.NewGuid();
        var product = new StocksProductFact(productId, Marketplace.Wb, "SKU-X", "Товар", "Футболки");
        var facts = new StocksFacts(
            [product],
            [
                new StocksSaleFact(Utc(2024, 3, 1, 10), 300m, 1, false, Marketplace.Wb, productId, "SKU-X"),
            ],
            [],
            [
                new StockDayFact(productId, "Коледино", From, 0, Utc(2024, 3, 1, 20)),
            ],
            [
                new StockLatestFact(productId, "Коледино", 0, Utc(2024, 3, 1, 20)),
            ]);

        var result = StocksMetricsCalculator.Calculate(
            facts,
            From,
            To,
            marketplace: null,
            category: null,
            sku: null,
            warehouse: null);

        var row = Assert.Single(result.BySku);
        Assert.Equal(1, row.OosDays);
        Assert.Equal(1, row.ObservedDays);
        Assert.Equal(0.00m, row.DaysOfCover);
        Assert.Equal(0.33m, row.AvgDailySales);
        Assert.Equal(0.33m, row.LostSalesUnits);
        Assert.Equal(100m, row.LostSalesEstimate);
        Assert.Equal(1, result.ObservedDays);
        Assert.Equal(
            [
                new StockDailyPoint(From, true, 0, 1),
                new StockDailyPoint(From.AddDays(1), false, null, null),
                new StockDailyPoint(From.AddDays(2), false, null, null),
            ],
            result.Series);
    }

    [Fact]
    public void Calculate_CategoryAndSkuFilters_LimitRows()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var p4 = Guid.NewGuid();
        var facts = BuildFacts(p1, p2, p3, p4);

        var categoryResult = StocksMetricsCalculator.Calculate(
            facts,
            From,
            To,
            marketplace: null,
            category: "Футболки",
            sku: null,
            warehouse: null);
        Assert.Equal([p1, p4], categoryResult.BySku.Select(row => row.ProductId).ToArray());

        var skuResult = StocksMetricsCalculator.Calculate(
            facts,
            From,
            To,
            marketplace: null,
            category: null,
            sku: " SKU-C ",
            warehouse: null);
        var only = Assert.Single(skuResult.BySku);
        Assert.Equal(p3, only.ProductId);
        Assert.Equal(1, skuResult.TotalStockUnits);
    }

    private static StocksFacts BuildFacts(
        Guid p1,
        Guid p2,
        Guid p3,
        Guid p4)
    {
        StocksProductFact[] products =
        [
            new(p1, Marketplace.Wb, "SKU-A", "Футболка", "Футболки"),
            new(p2, Marketplace.Wb, "SKU-B", "Кепка", "Кепки"),
            new(p3, Marketplace.Ozon, "SKU-C", "Термокружка", "Термо"),
            new(p4, Marketplace.Wb, "SKU-D", "Шоппер", "Футболки"),
        ];

        CostFact[] costs =
        [
            new("SKU-A", new DateOnly(2024, 1, 1), 60m, 20m, 20m),
            new("SKU-C", new DateOnly(2024, 1, 1), 120m, 40m, 40m),
        ];

        StocksSaleFact[] sales =
        [
            new(Utc(2024, 3, 1, 10), 1500m, 3, false, Marketplace.Wb, p1, "SKU-A"),
            new(Utc(2024, 3, 2, 10), 500m, 1, false, Marketplace.Wb, p1, "SKU-A"),
            new(Utc(2024, 3, 3, 10), -500m, -1, true, Marketplace.Wb, p1, "SKU-A"),
            new(Utc(2024, 3, 1, 10), 300m, 1, false, Marketplace.Wb, p2, "SKU-B"),
            new(Utc(2024, 3, 2, 10), 200m, 2, false, Marketplace.Ozon, p3, "SKU-C"),
            new(Utc(2024, 3, 1, 10), 100m, 1, false, Marketplace.Wb, p4, "SKU-D"),
        ];

        var daily = new List<StockDayFact>();
        AddDay(daily, p1, "Коледино", From, 5, 20);
        AddDay(daily, p1, "Коледино", From, 9, 8);
        AddDay(daily, p1, "Казань", From, 2, 20);
        AddDay(daily, p1, "Коледино", From.AddDays(1), 10, 8);
        AddDay(daily, p1, "Коледино", From.AddDays(1), 0, 20);
        AddDay(daily, p1, "Казань", From.AddDays(1), 4, 20);
        AddDay(daily, p1, "Коледино", From.AddDays(2), 3, 20);
        AddDay(daily, p1, "Казань", From.AddDays(2), 0, 20);

        AddDay(daily, p2, "Коледино", From, 0, 20);
        AddDay(daily, p2, "Коледино", From.AddDays(1), 0, 20);
        AddDay(daily, p2, "Коледино", From.AddDays(2), 2, 20);

        AddDay(daily, p3, "FBO", From, 1, 20);
        AddDay(daily, p3, "FBO", From.AddDays(1), 1, 20);
        AddDay(daily, p3, "FBO", From.AddDays(2), 1, 20);

        StockLatestFact[] latest =
        [
            new(p1, "Коледино", 3, Utc(2024, 3, 3, 20)),
            new(p1, "Казань", 0, Utc(2024, 3, 3, 20)),
            new(p2, "Коледино", 2, Utc(2024, 3, 3, 20)),
            new(p3, "FBO", 1, Utc(2024, 3, 3, 20)),
        ];

        return new StocksFacts(products, sales, costs, daily, latest);
    }

    private static void AddDay(
        List<StockDayFact> rows,
        Guid productId,
        string warehouse,
        DateOnly day,
        int quantity,
        int hour)
        => rows.Add(new StockDayFact(
            productId,
            warehouse,
            day,
            quantity,
            Utc(day.Year, day.Month, day.Day, hour)));

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0)
        => new(year, month, day, hour, 0, 0, TimeSpan.Zero);
}
