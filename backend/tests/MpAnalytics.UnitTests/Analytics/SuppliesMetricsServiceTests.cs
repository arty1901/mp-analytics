using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Analytics;

public sealed class SuppliesMetricsServiceTests
{
    private static readonly DateOnly From = new(2026, 12, 10);
    private static readonly DateOnly To = new(2026, 12, 11);

    [Fact]
    public async Task GetAsync_CalculatesAcceptanceDiscrepancyOnTimeAndBreakdowns()
    {
        var service = new SuppliesMetricsService(new FakeSuppliesRepository(BuildFacts()));

        var result = await service.GetAsync(
            new SuppliesQuery(From, To, null, null),
            CancellationToken.None);

        Assert.Equal(3, result.Current.SupplyCount);
        Assert.Equal(35, result.Current.PlannedUnits);
        Assert.Equal(29, result.Current.AcceptedUnits);
        Assert.Equal(1, result.Current.RejectedUnits);
        Assert.Equal(6, result.Current.DiscrepancyUnits);
        Assert.Equal(2, result.Current.AcceptedSupplyCount);
        Assert.Equal(1, result.Current.OnTimeSupplyCount);
        Assert.Equal(82.86m, result.Current.AcceptanceRatePercent);
        Assert.Equal(50m, result.Current.OnTimePercent);
        Assert.Equal(0.92m, result.Current.AverageAcceptanceDays);
        Assert.Equal(1, result.Previous.SupplyCount);
        Assert.Equal(100m, result.Previous.AcceptanceRatePercent);
        Assert.Equal(0m, result.Previous.AverageAcceptanceDays);

        Assert.Equal(["Коледино", "Хоргос"], result.Warehouses);
        Assert.Equal(2, result.Series.Count);
        Assert.Equal(2, result.Series[0].SupplyCount);
        Assert.Equal(15, result.Series[0].PlannedUnits);
        Assert.Equal(9, result.Series[0].AcceptedUnits);
        Assert.Equal(1, result.Series[1].SupplyCount);

        Assert.Equal(2, result.ByStatus.Count);
        Assert.Equal("accepted", result.ByStatus[0].Status);
        Assert.Equal(2, result.ByStatus[0].Count);
        Assert.Equal("Принята", result.ByStatus[0].Label);
        Assert.Equal("in_transit", result.ByStatus[1].Status);

        Assert.Equal(2, result.ByWarehouse.Count);
        Assert.Equal("Коледино", result.ByWarehouse[0].WarehouseName);
        Assert.Equal(60m, result.ByWarehouse[0].AcceptanceRatePercent);
        Assert.Equal("Хоргос", result.ByWarehouse[1].WarehouseName);
        Assert.Equal(100m, result.ByWarehouse[1].AcceptanceRatePercent);

        Assert.Equal(3, result.Supplies.Count);
        Assert.Equal("S-2", result.Supplies[0].Number);
        Assert.True(result.Supplies[0].OnTime);
        Assert.Equal("S-1", result.Supplies[1].Number);
        Assert.False(result.Supplies[1].OnTime);
        Assert.Null(result.Supplies[2].OnTime);
        Assert.Equal(5, result.Supplies[2].DiscrepancyUnits);
    }

    [Fact]
    public async Task GetAsync_AppliesWarehouseAndMarketplaceFilters()
    {
        var service = new SuppliesMetricsService(new FakeSuppliesRepository(BuildFacts()));

        var warehouse = await service.GetAsync(
            new SuppliesQuery(From, To, null, "коледино"),
            CancellationToken.None);
        var ozon = await service.GetAsync(
            new SuppliesQuery(From, To, Marketplace.Ozon, null),
            CancellationToken.None);
        var empty = await new SuppliesMetricsService(
                new FakeSuppliesRepository(new SuppliesFacts([])))
            .GetAsync(new SuppliesQuery(From, To, null, null), CancellationToken.None);

        Assert.Equal(2, warehouse.Current.SupplyCount);
        Assert.Equal(15, warehouse.Current.PlannedUnits);
        Assert.Equal(9, warehouse.Current.AcceptedUnits);
        Assert.Equal(1, ozon.Current.SupplyCount);
        Assert.Equal(20, ozon.Current.PlannedUnits);
        Assert.Equal(100m, ozon.Current.AcceptanceRatePercent);
        Assert.Equal(0, empty.Current.SupplyCount);
        Assert.Null(empty.Current.AcceptanceRatePercent);
        Assert.Null(empty.Current.AverageAcceptanceDays);
        Assert.Empty(empty.Supplies);
    }

    private static SuppliesFacts BuildFacts()
    {
        var day10 = Time(new DateOnly(2026, 12, 10), 10);
        var day10Later = Time(new DateOnly(2026, 12, 10), 12);
        var day11 = Time(new DateOnly(2026, 12, 11), 9);
        var day9 = Time(new DateOnly(2026, 12, 9), 10);
        return new SuppliesFacts(
        [
            new(Marketplace.Wb, "ext-1", "S-1", "accepted", "Коледино",
                day10, day10Later, day11, 10, 9, 1),
            new(Marketplace.Ozon, "ext-2", "S-2", "accepted", "Хоргос",
                Time(new DateOnly(2026, 12, 11), 10),
                Time(new DateOnly(2026, 12, 10), 10),
                Time(new DateOnly(2026, 12, 11), 9),
                20, 20, 0),
            new(Marketplace.Wb, "ext-3", "S-3", "in_transit", "Коледино",
                Time(new DateOnly(2026, 12, 10), 9),
                day10,
                null,
                5, 0, 0),
            new(Marketplace.Wb, "ext-prev", "S-PREV", "accepted", "Коледино",
                day9, day9, day9, 5, 5, 0),
        ]);
    }

    private static DateTimeOffset Time(DateOnly day, int hour)
        => MoscowTime.DayStartUtc(day).AddHours(hour - 3);

    private sealed class FakeSuppliesRepository(SuppliesFacts facts) : ISuppliesRepository
    {
        public Task<SuppliesFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }
}
