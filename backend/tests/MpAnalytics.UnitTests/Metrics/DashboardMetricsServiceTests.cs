using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Metrics;

public sealed class DashboardMetricsServiceTests
{
    [Fact]
    public async Task AssortmentService_RejectsInvalidPeriods()
    {
        var service = new AssortmentMetricsService(new FakeAssortmentRepository(), new AssortmentOptions());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetAsync(
            new AssortmentQuery(new DateOnly(2024, 3, 2), new DateOnly(2024, 3, 1), null, null, null),
            CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetAsync(
            new AssortmentQuery(new DateOnly(2023, 1, 1), new DateOnly(2024, 1, 2), null, null, null),
            CancellationToken.None));
    }

    [Fact]
    public async Task StocksService_RejectsInvalidPeriod()
    {
        var service = new StocksMetricsService(new FakeStocksRepository());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetAsync(
            new StocksQuery(new DateOnly(2024, 3, 2), new DateOnly(2024, 3, 1), null, null, null, null),
            CancellationToken.None));
    }

    [Fact]
    public async Task AdsService_LoadsPreviousPeriodAndComputesComparison()
    {
        var adsRepository = new FakeAdsRepository(
            new AdsFacts(
            [
                new AdStatFact(
                    new DateOnly(2024, 3, 1),
                    Marketplace.Wb,
                    "c1",
                    "Campaign",
                    null,
                    null,
                    null,
                    null,
                    1000,
                    20,
                    100m,
                    500m,
                    5),
                new AdStatFact(
                    new DateOnly(2024, 2, 28),
                    Marketplace.Wb,
                    "c1",
                    "Campaign",
                    null,
                    null,
                    null,
                    null,
                    500,
                    10,
                    50m,
                    200m,
                    2),
            ]));
        var metricsRepository = new FakeMetricsRepository(
            new MetricsFacts(
                [],
                [
                    new SaleLineFact(
                        new DateTimeOffset(2024, 3, 1, 10, 0, 0, TimeSpan.Zero),
                        1000m,
                        1,
                        false,
                        Marketplace.Wb,
                        Guid.NewGuid(),
                        "SKU-1"),
                ],
                [],
                []));
        var service = new AdsMetricsService(adsRepository, metricsRepository);

        var result = await service.GetAsync(
            new AdsQuery(
                new DateOnly(2024, 3, 1),
                new DateOnly(2024, 3, 2),
                Marketplace.Wb,
                null,
                null,
                null),
            CancellationToken.None);

        Assert.Equal(new DateOnly(2024, 2, 28), adsRepository.RequestedFrom);
        Assert.Equal(new DateOnly(2024, 2, 28), result.PreviousFrom);
        Assert.Equal(new DateOnly(2024, 2, 29), result.PreviousTo);
        Assert.Equal(new DateOnly(2024, 2, 28), metricsRepository.RequestedFrom);
        Assert.Equal(1000m, result.GmvBought);
        Assert.Equal(100m, result.Current.Spend);
        Assert.Equal(50m, result.Previous.Spend);
    }

    private sealed class FakeAssortmentRepository : IAssortmentRepository
    {
        public Task<AssortmentFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(new AssortmentFacts([], [], [], []));
    }

    private sealed class FakeStocksRepository : IStocksRepository
    {
        public Task<StocksFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(new StocksFacts([], [], [], [], []));
    }

    private sealed class FakeAdsRepository(AdsFacts facts) : IAdsRepository
    {
        public DateOnly RequestedFrom { get; private set; }

        public Task<AdsFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
        {
            RequestedFrom = fromDate;
            return Task.FromResult(facts);
        }
    }

    private sealed class FakeMetricsRepository(MetricsFacts facts) : IMetricsRepository
    {
        public DateOnly RequestedFrom { get; private set; }

        public Task<MetricsFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
        {
            RequestedFrom = fromDate;
            return Task.FromResult(facts);
        }
    }
}
