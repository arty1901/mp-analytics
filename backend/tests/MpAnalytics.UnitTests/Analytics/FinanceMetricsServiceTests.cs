using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Analytics;

public sealed class FinanceMetricsServiceTests
{
    private static readonly DateOnly From = new(2026, 12, 10);
    private static readonly DateOnly To = new(2026, 12, 11);
    private static readonly Guid ProductA = Guid.CreateVersion7();
    private static readonly Guid ProductB = Guid.CreateVersion7();

    [Fact]
    public async Task GetAsync_CalculatesFinanceUnitEconomicsReconciliationSeriesAndSkuRows()
    {
        var service = CreateService(BuildFacts());

        var result = await service.GetAsync(
            new FinanceQuery(From, To, null, null, null),
            CancellationToken.None);

        var current = result.Current;
        Assert.Equal(2300m, current.Revenue);
        Assert.Equal(250m, current.Commission);
        Assert.Equal(80m, current.Logistics);
        Assert.Equal(10m, current.Storage);
        Assert.Equal(10m, current.Acquiring);
        Assert.Equal(20m, current.Penalties);
        Assert.Equal(5m, current.Deductions);
        Assert.Equal(3m, current.OtherDeductions);
        Assert.Equal(378m, current.TotalDeductions);
        Assert.Equal(1922m, current.NetRevenue);
        Assert.Equal(700m, current.Payouts);
        Assert.Equal(900m, current.Cogs);
        Assert.Equal(170m, current.Ads);
        Assert.Equal(852m, current.ContributionMargin);
        Assert.Equal(37.04m, current.ContributionMarginPercent);
        Assert.Equal(2300m, current.GmvOrdered);
        Assert.Equal(2300m, current.GmvBought);
        Assert.Equal(3, current.OrdersCount);
        Assert.Equal(3, current.Buyouts);
        Assert.Equal(4, current.UnitsBought);
        Assert.Equal(0, current.UnitsWithoutCost);
        Assert.Equal(14, current.OperationsCount);

        Assert.Equal(600m, result.Previous.Revenue);
        Assert.Equal(470m, result.Previous.NetRevenue);
        Assert.Equal(70m, result.Previous.ContributionMargin);

        Assert.Equal(FinanceReconciliationStatus.Matched, result.Reconciliation.Status);
        Assert.Equal(0m, result.Reconciliation.Difference);
        Assert.Equal(3, result.Reconciliation.FinanceOrdersCount);
        Assert.Equal(FinanceReconciliationStatus.Matched, result.PreviousReconciliation.Status);

        Assert.Equal(2, result.Series.Count);
        Assert.Equal(1500m, result.Series[0].Revenue);
        Assert.Equal(368m, result.Series[0].TotalDeductions);
        Assert.Equal(1132m, result.Series[0].NetRevenue);
        Assert.Equal(500m, result.Series[0].Cogs);
        Assert.Equal(120m, result.Series[0].Ads);
        Assert.Equal(512m, result.Series[0].ContributionMargin);
        Assert.Equal(790m, result.Series[1].NetRevenue);
        Assert.Equal(340m, result.Series[1].ContributionMargin);

        Assert.Equal("sale", result.ByOperationType[0].OperationType);
        Assert.Equal(2300m, result.ByOperationType[0].Amount);
        Assert.Contains(result.ByOperationType, row =>
            row.OperationType == FinanceOperationTypes.Commission && row.Amount == 250m);

        Assert.Equal(2, result.BySku.Count);
        var wb = result.BySku[0];
        Assert.Equal(ProductA, wb.ProductId);
        Assert.Equal("WB-A", wb.VendorCode);
        Assert.Equal(1800m, wb.Revenue);
        Assert.Equal(248m, wb.TotalDeductions);
        Assert.Equal(1552m, wb.NetRevenue);
        Assert.Equal(800m, wb.Cogs);
        Assert.Equal(150m, wb.Ads);
        Assert.Equal(602m, wb.ContributionMargin);
        Assert.Equal(33.44m, wb.ContributionMarginPercent);
        Assert.Equal(2, wb.UnitsBought);
        Assert.Equal(301m, wb.ContributionPerUnit);
        var ozon = result.BySku[1];
        Assert.Equal(ProductB, ozon.ProductId);
        Assert.Equal(500m, ozon.Revenue);
        Assert.Equal(130m, ozon.TotalDeductions);
        Assert.Equal(370m, ozon.NetRevenue);
        Assert.Equal(250m, ozon.ContributionMargin);
        Assert.Equal(50m, ozon.ContributionMarginPercent);
        Assert.Equal(125m, ozon.ContributionPerUnit);

        Assert.Equal(14, result.Operations.Count);
        Assert.All(result.Operations, row => Assert.False(string.IsNullOrWhiteSpace(row.OperationTypeLabel)));
        Assert.Contains("Одежда", result.Categories);
        Assert.Contains("Посуда", result.Categories);
    }

    [Fact]
    public async Task GetAsync_DetectsMismatchUnavailableAndAppliesFilters()
    {
        var facts = BuildFacts();
        var mismatchOperations = facts.Finance.Operations
            .Select(operation => operation.ExternalId == "s3"
                ? operation with { Amount = 200m }
                : operation)
            .ToList();
        var mismatchService = CreateService(facts with
        {
            Finance = new FinanceFacts(mismatchOperations),
        });

        var mismatch = await mismatchService.GetAsync(
            new FinanceQuery(From, To, null, null, null),
            CancellationToken.None);
        var ozon = await service(facts).GetAsync(
            new FinanceQuery(From, To, Marketplace.Ozon, null, null),
            CancellationToken.None);
        var bySku = await service(facts).GetAsync(
            new FinanceQuery(From, To, null, null, "wb-a"),
            CancellationToken.None);
        var unavailable = await CreateService(facts with
        {
            Finance = new FinanceFacts(facts.Finance.Operations
                .Where(operation => operation.OperationType != FinanceOperationTypes.Sale)
                .ToList()),
        }).GetAsync(new FinanceQuery(From, To, null, null, null), CancellationToken.None);

        Assert.Equal(FinanceReconciliationStatus.Mismatch, mismatch.Reconciliation.Status);
        Assert.Equal(300m, mismatch.Reconciliation.Difference);
        Assert.Equal(13.04m, mismatch.Reconciliation.DifferencePercent);
        Assert.Equal(500m, ozon.Current.Revenue);
        Assert.Equal(370m, ozon.Current.NetRevenue);
        Assert.Single(ozon.BySku);
        Assert.Equal(ProductB, ozon.BySku[0].ProductId);
        Assert.Single(bySku.BySku);
        Assert.Equal(1800m, bySku.Current.Revenue);
        Assert.Equal(602m, bySku.Current.ContributionMargin);
        Assert.Equal(FinanceReconciliationStatus.Unavailable, unavailable.Reconciliation.Status);
        Assert.Equal(0, unavailable.Reconciliation.FinanceSalesOperationsCount);
        Assert.Null(unavailable.Reconciliation.DifferencePercent);
    }

    [Fact]
    public async Task GetAsync_NullSaleVendorCode_FallsBackToProductVendorCodeForCogs()
    {
        var facts = BuildFacts();
        var salesWithoutVendorCode = facts.Metrics.SaleLines
            .Select(sale => sale.Marketplace == Marketplace.Wb && sale.VendorCode == "WB-A"
                ? sale with { VendorCode = null }
                : sale)
            .ToList();
        var service = CreateService(facts with
        {
            Metrics = facts.Metrics with { SaleLines = salesWithoutVendorCode },
        });

        var result = await service.GetAsync(
            new FinanceQuery(From, To, null, null, null),
            CancellationToken.None);

        Assert.Equal(900m, result.Current.Cogs);
        Assert.Equal(0, result.Current.UnitsWithoutCost);
        Assert.Equal(500m, result.Series[0].Cogs);
        Assert.Equal(400m, result.Series[1].Cogs);
    }

    private static FinanceMetricsService service(AnalyticsFacts facts)
        => CreateService(facts);

    private static FinanceMetricsService CreateService(AnalyticsFacts facts)
        => new(
            new FakeFinanceRepository(facts.Finance),
            new FakeMetricsRepository(facts.Metrics),
            new FakeAdsRepository(facts.Ads));

    private static AnalyticsFacts BuildFacts()
    {
        ProductFact[] products =
        [
            new(ProductA, Marketplace.Wb, "wb-1", "WB-A", "Куртка", "Одежда"),
            new(ProductB, Marketplace.Ozon, "oz-2", "OZ-B", "Кружка", "Посуда"),
        ];
        var day10 = Time(From, 10);
        var day11 = Time(To, 10);
        var previous = Time(new DateOnly(2026, 12, 9), 10);
        OrderLineFact[] orders =
        [
            new(day10, 1000m, 1, false, "o1", Marketplace.Wb, ProductA, "WB-A"),
            new(day11, 800m, 1, false, "o2", Marketplace.Wb, ProductA, "WB-A"),
            new(day10, 500m, 2, false, "o3", Marketplace.Ozon, ProductB, "OZ-B"),
            new(previous, 600m, 1, false, "p1", Marketplace.Wb, ProductA, "WB-A"),
        ];
        SaleLineFact[] sales =
        [
            new(day10, 1000m, 1, false, Marketplace.Wb, ProductA, "WB-A"),
            new(day11, 800m, 1, false, Marketplace.Wb, ProductA, "WB-A"),
            new(day10, 500m, 2, false, Marketplace.Ozon, ProductB, "OZ-B"),
            new(previous, 600m, 1, false, Marketplace.Wb, ProductA, "WB-A"),
        ];
        CostFact[] costs =
        [
            new("WB-A", new DateOnly(2026, 11, 1), 400m, 0m, 0m),
            new("OZ-B", new DateOnly(2026, 11, 1), 50m, 0m, 0m),
        ];
        FinanceOperationFact[] operations =
        [
            Op("s1", day10, FinanceOperationTypes.Sale, "o1", ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 1000m),
            Op("s2", day11, FinanceOperationTypes.Sale, "o2", ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 800m),
            Op("s3", day10, FinanceOperationTypes.Sale, "o3", ProductB, "oz-2", "OZ-B", "Кружка", "Посуда", 500m),
            Op("c1", day10, FinanceOperationTypes.Commission, "o1", ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 150m),
            Op("l1", day10, FinanceOperationTypes.Logistics, "o1", ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 50m),
            Op("st1", day11, FinanceOperationTypes.Storage, null, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 10m),
            Op("ac1", day10, FinanceOperationTypes.Acquiring, "o1", ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 10m),
            Op("pe1", day10, FinanceOperationTypes.Penalty, null, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 20m),
            Op("de1", day10, FinanceOperationTypes.Deduction, null, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 5m),
            Op("ot1", day10, FinanceOperationTypes.Other, null, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 3m),
            Op("po1", day10, FinanceOperationTypes.Payout, null, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 500m),
            Op("c2", day10, FinanceOperationTypes.Commission, "o3", ProductB, "oz-2", "OZ-B", "Кружка", "Посуда", 100m),
            Op("l2", day10, FinanceOperationTypes.Logistics, "o3", ProductB, "oz-2", "OZ-B", "Кружка", "Посуда", 30m),
            Op("po2", day10, FinanceOperationTypes.Payout, null, ProductB, "oz-2", "OZ-B", "Кружка", "Посуда", 200m),
            Op("ps1", previous, FinanceOperationTypes.Sale, "p1", ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 600m),
            Op("pc1", previous, FinanceOperationTypes.Commission, "p1", ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 100m),
            Op("pl1", previous, FinanceOperationTypes.Logistics, "p1", ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 20m),
            Op("ppe1", previous, FinanceOperationTypes.Penalty, null, ProductA, "wb-1", "WB-A", "Куртка", "Одежда", 10m),
        ];
        AdStatFact[] ads =
        [
            Ad(From, Marketplace.Wb, "camp", ProductA, "WB-A", "Куртка", "Одежда", 100m),
            Ad(To, Marketplace.Wb, "camp", ProductA, "WB-A", "Куртка", "Одежда", 50m),
            Ad(From, Marketplace.Ozon, "camp2", ProductB, "OZ-B", "Кружка", "Посуда", 20m),
        ];
        return new AnalyticsFacts(
            new FinanceFacts(operations),
            new MetricsFacts(orders, sales, products, costs),
            new AdsFacts(ads));
    }

    private static DateTimeOffset Time(DateOnly day, int hour)
        => MoscowTime.DayStartUtc(day).AddHours(hour - 3);

    private static FinanceOperationFact Op(
        string externalId,
        DateTimeOffset date,
        string type,
        string? orderNumber,
        Guid productId,
        string productExternalId,
        string vendorCode,
        string title,
        string category,
        decimal amount)
        => new(
            productId,
            externalId is "s3" or "c2" or "l2" or "po2"
                ? Marketplace.Ozon
                : Marketplace.Wb,
            externalId,
            date,
            type,
            orderNumber,
            productExternalId,
            vendorCode,
            title,
            category,
            amount,
            null);

    private static AdStatFact Ad(
        DateOnly date,
        Marketplace marketplace,
        string campaign,
        Guid productId,
        string vendorCode,
        string title,
        string category,
        decimal spend)
        => new(date, marketplace, campaign, "Кампания", productId, vendorCode, title, category, 1000, 10, spend, 0m, 1);

    private sealed record AnalyticsFacts(FinanceFacts Finance, MetricsFacts Metrics, AdsFacts Ads);

    private sealed class FakeFinanceRepository(FinanceFacts facts) : IFinanceRepository
    {
        public Task<FinanceFacts> GetFactsAsync(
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

    private sealed class FakeAdsRepository(AdsFacts facts) : IAdsRepository
    {
        public Task<AdsFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }
}
